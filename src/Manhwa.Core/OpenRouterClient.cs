using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Manhwa.Core;

public sealed class OpenRouterException(int status, string body)
    : Exception($"OpenRouter returned HTTP {status}: {Truncate(body, 800)}")
{
    public int Status { get; } = status;
    public string Body { get; } = body;

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max] + "...";
}

public sealed record ChatResult(string Content, int InputTokens, int OutputTokens, decimal CostUsd, TimeSpan Elapsed);

public sealed record ImageResult(byte[] Bytes, string MediaType, decimal CostUsd, TimeSpan Elapsed);

public sealed record SpeechResult(byte[] Bytes, string? GenerationId, decimal? CostUsd, TimeSpan Elapsed);

/// <summary>
/// Thin wrapper over the OpenRouter REST API: chat completions, the Images API and the Speech API.
/// </summary>
public sealed class OpenRouterClient : IDisposable
{
    private readonly HttpClient _http;

    public const string DefaultBaseUrl = "https://openrouter.ai/api/v1/";

    public OpenRouterClient(string apiKey, string? baseUrl = null)
    {
        _http = new HttpClient
        {
            BaseAddress = new Uri(string.IsNullOrWhiteSpace(baseUrl) ? DefaultBaseUrl : baseUrl.TrimEnd('/') + "/"),
            Timeout = TimeSpan.FromMinutes(5),
        };
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        _http.DefaultRequestHeaders.Add("X-Title", "Manhwa Studio Spike");
    }

    public void Dispose() => _http.Dispose();

    /// <summary>Records every paid call and refuses calls over the daily cap or a story's budget. Optional.</summary>
    public SpendLedger? Ledger { get; set; }

    public Task<ChatResult> ChatAsync(
        string model, string system, string user, JsonObject? extra = null, CancellationToken ct = default) =>
        ChatCoreAsync(model, system, JsonValue.Create(user), extra, ct);

    /// <summary>A chat turn with images (data URLs or https URLs) after the text, for vision models.</summary>
    public Task<ChatResult> ChatWithImagesAsync(
        string model, string system, string user, IEnumerable<string> images, JsonObject? extra = null, CancellationToken ct = default)
    {
        var parts = new JsonArray { new JsonObject { ["type"] = "text", ["text"] = user } };
        foreach (var url in images)
        {
            parts.Add(new JsonObject { ["type"] = "image_url", ["image_url"] = new JsonObject { ["url"] = url } });
        }
        return ChatCoreAsync(model, system, parts, extra, ct);
    }

    private async Task<ChatResult> ChatCoreAsync(
        string model, string system, JsonNode userContent, JsonObject? extra, CancellationToken ct)
    {
        var body = new JsonObject
        {
            ["model"] = model,
            ["messages"] = new JsonArray(
                new JsonObject { ["role"] = "system", ["content"] = system },
                new JsonObject { ["role"] = "user", ["content"] = userContent }),
            ["usage"] = new JsonObject { ["include"] = true },
        };
        if (extra is not null)
        {
            foreach (var (key, value) in extra)
            {
                body[key] = value?.DeepClone();
            }
        }

        Ledger?.Check(model);
        var sw = Stopwatch.StartNew();
        using var resp = await _http.PostAsync("chat/completions", AsJson(body), ct);
        var text = await resp.Content.ReadAsStringAsync(ct);
        sw.Stop();
        if (!resp.IsSuccessStatusCode)
        {
            throw new OpenRouterException((int)resp.StatusCode, text);
        }

        var root = JsonNode.Parse(text) ?? throw new InvalidOperationException("Empty chat response.");
        var content = Str(root["choices"]?[0]?["message"]?["content"]) ?? "";
        var usage = root["usage"];
        Ledger?.Record(userContent is JsonArray ? "vision" : "writing", model, Dec(usage?["cost"]));
        return new ChatResult(
            content,
            Int(usage?["prompt_tokens"]),
            Int(usage?["completion_tokens"]),
            Dec(usage?["cost"]),
            sw.Elapsed);
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> NoSeedModels = new();

    private static readonly string[] Nudges =
    [
        "Camera slightly to the left.", "Camera slightly to the right.", "Slightly lower camera angle.",
        "Slightly higher camera angle.", "Framed a touch closer.", "Framed a touch wider.",
        "Subject turned slightly left.", "Subject turned slightly right.",
    ];

    private static string Shorten(string text) => text.Length <= 200 ? text : text[..200] + "...";

    public async Task<ImageResult> ImageAsync(
        string model,
        string prompt,
        string aspectRatio,
        string resolution,
        string quality,
        IReadOnlyList<string>? referenceDataUrls = null,
        CancellationToken ct = default)
    {
        var body = new JsonObject
        {
            ["model"] = model,
            ["prompt"] = prompt,
            ["aspect_ratio"] = aspectRatio,
            ["resolution"] = resolution,
            ["quality"] = quality,
            ["output_format"] = "png",
            ["response_format"] = "b64_json",
        };
        // A fresh seed every call, so a redraw gives a new picture. Models that refuse a seed get a small random
        // camera nudge in the prompt instead, which is enough to make the picture differ.
        if (NoSeedModels.ContainsKey(model))
        {
            body["prompt"] = prompt + " " + Nudges[Random.Shared.Next(Nudges.Length)];
        }
        else
        {
            body["seed"] = Random.Shared.Next(1, 999_999);
        }
        if (referenceDataUrls is { Count: > 0 })
        {
            var refs = new JsonArray();
            foreach (var url in referenceDataUrls)
            {
                refs.Add(new JsonObject
                {
                    ["type"] = "image_url",
                    ["image_url"] = new JsonObject { ["url"] = url },
                });
            }
            body["input_references"] = refs;
        }

        Ledger?.Check(model);
        var sw = Stopwatch.StartNew();
        var (status, text) = await PostAsync("images", body, ct);

        // The docs list png/jpeg output but not the exact field name; drop it if the API rejects it.
        if (status == 400 && text.Contains("output_format", StringComparison.OrdinalIgnoreCase))
        {
            Console.WriteLine("  (API rejected output_format; retrying without it)");
            body.Remove("output_format");
            (status, text) = await PostAsync("images", body, ct);
        }
        if (status == 400 && body.ContainsKey("seed") && text.Contains("seed", StringComparison.OrdinalIgnoreCase))
        {
            // Remember, so later images skip the wasted round trip.
            NoSeedModels[model] = true;
            Console.WriteLine($"  ({model} does not take a seed; using a prompt variation instead. API said: {Shorten(text)})");
            body.Remove("seed");
            body["prompt"] = prompt + " " + Nudges[Random.Shared.Next(Nudges.Length)];
            (status, text) = await PostAsync("images", body, ct);
        }
        if (status is < 200 or > 299)
        {
            throw new OpenRouterException(status, text);
        }

        var root = JsonNode.Parse(text) ?? throw new InvalidOperationException("Empty image response.");
        var item = root["data"]?[0] ?? throw new InvalidOperationException("Image response had no data: " + text);
        var mediaType = Str(item["media_type"]) ?? "image/png";
        byte[] bytes;
        var b64 = Str(item["b64_json"]);
        if (!string.IsNullOrEmpty(b64))
        {
            bytes = Convert.FromBase64String(b64);
        }
        else
        {
            var url = Str(item["url"]) ?? throw new InvalidOperationException("Image response had no b64_json or url.");
            using var plain = new HttpClient();
            bytes = await plain.GetByteArrayAsync(url, ct);
        }
        sw.Stop();
        Ledger?.Record("images", model, Dec(root["usage"]?["cost"]));
        return new ImageResult(bytes, mediaType, Dec(root["usage"]?["cost"]), sw.Elapsed);
    }

    public async Task<SpeechResult> SpeechAsync(string model, string input, string? voice, CancellationToken ct = default)
    {
        var body = new JsonObject
        {
            ["model"] = model,
            ["input"] = input,
            ["response_format"] = "mp3",
        };
        if (!string.IsNullOrWhiteSpace(voice))
        {
            body["voice"] = voice;
        }

        Ledger?.Check(model);
        var sw = Stopwatch.StartNew();
        using var resp = await _http.PostAsync("audio/speech", AsJson(body), ct);
        var bytes = await resp.Content.ReadAsByteArrayAsync(ct);
        sw.Stop();
        var contentType = resp.Content.Headers.ContentType?.MediaType ?? "";
        if (!resp.IsSuccessStatusCode || contentType.Contains("json", StringComparison.OrdinalIgnoreCase))
        {
            throw new OpenRouterException((int)resp.StatusCode, Encoding.UTF8.GetString(bytes));
        }

        string? generationId = resp.Headers.TryGetValues("X-Generation-Id", out var ids) ? ids.FirstOrDefault() : null;
        decimal? cost = generationId is null || SpendLedger.IsFree(model)
            ? null
            : await TryGetGenerationCostAsync(generationId, ct);
        Ledger?.Record("voice", model, cost ?? 0);
        return new SpeechResult(bytes, generationId, cost, sw.Elapsed);
    }

    /// <summary>Raw JSON listing every speech model with its supported parameters (including voice enums).</summary>
    public async Task<string?> GetSpeechModelsAsync(CancellationToken ct = default)
    {
        using var resp = await _http.GetAsync("audio/speech/models", ct);
        return resp.IsSuccessStatusCode ? await resp.Content.ReadAsStringAsync(ct) : null;
    }

    /// <summary>Generation stats can lag a few seconds behind the request.</summary>
    private async Task<decimal?> TryGetGenerationCostAsync(string id, CancellationToken ct)
    {
        for (var attempt = 0; attempt < 4; attempt++)
        {
            await Task.Delay(TimeSpan.FromSeconds(1.5 * (attempt + 1)), ct);
            using var resp = await _http.GetAsync($"generation?id={Uri.EscapeDataString(id)}", ct);
            if (!resp.IsSuccessStatusCode)
            {
                continue;
            }
            var root = JsonNode.Parse(await resp.Content.ReadAsStringAsync(ct));
            var cost = root?["data"]?["total_cost"];
            if (cost is not null)
            {
                return Dec(cost);
            }
        }
        return null;
    }

    private async Task<(int Status, string Text)> PostAsync(string path, JsonObject body, CancellationToken ct)
    {
        using var resp = await _http.PostAsync(path, AsJson(body), ct);
        return ((int)resp.StatusCode, await resp.Content.ReadAsStringAsync(ct));
    }

    private static StringContent AsJson(JsonNode body) =>
        new(body.ToJsonString(), Encoding.UTF8, "application/json");

    private static string? Str(JsonNode? n) =>
        n is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    private static int Int(JsonNode? n) =>
        n is JsonValue v && v.TryGetValue<int>(out var i) ? i : 0;

    internal static decimal Dec(JsonNode? n)
    {
        if (n is not JsonValue v)
        {
            return 0m;
        }
        if (v.TryGetValue<decimal>(out var d))
        {
            return d;
        }
        return v.TryGetValue<string>(out var s) && decimal.TryParse(s, System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var parsed) ? parsed : 0m;
    }
}
