using System.Collections.Concurrent;
using System.Text.Json.Nodes;

namespace Manhwa.Core;

public sealed record VoiceInfo(string Id, string? Name, string? Details);

/// <summary>
/// The voices OpenRouter offers for a speech model, with one short sample per voice stored on disk.
/// A sample is recorded once and reused, so browsing voices costs nothing after the first listen.
/// Layout: {dataDir}/voices/{model}/voices.json and {dataDir}/voices/{model}/samples/{voice}.mp3
/// </summary>
public sealed class VoiceLibrary(OpenRouterClient client, string dataDir)
{
    public const string SampleText =
        "He was the best pilot the fleet ever had. Then he lost everything. [excited] Tonight, he gets one last chance.";

    private readonly ConcurrentDictionary<string, SemaphoreSlim> _locks = new();

    public string DataDir { get; } = dataDir;

    /// <summary>
    /// Voices for a model: Fish Audio's featured voices for Fish models (OpenRouter lists none for them), otherwise
    /// the voice enum OpenRouter publishes for the model; plus any voices added by id. The OpenRouter list is cached
    /// in {dataDir}/voices/speech-models.json until <paramref name="refresh"/> is set.
    /// </summary>
    public async Task<IReadOnlyList<VoiceInfo>> GetVoicesAsync(string model, bool refresh = false, CancellationToken ct = default)
    {
        var voices = new List<VoiceInfo>();
        if (FishVoices.Applies(model))
        {
            voices.AddRange(FishVoices.Featured);
        }
        else
        {
            var file = Path.Combine(DataDir, "voices", "speech-models.json");
            string? raw;
            if (!refresh && File.Exists(file))
            {
                raw = await File.ReadAllTextAsync(file, ct);
            }
            else
            {
                raw = await client.GetSpeechModelsAsync(ct);
                if (raw is not null)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                    await File.WriteAllTextAsync(file, raw, ct);
                }
            }
            if (raw is not null)
            {
                voices.AddRange(ParseVoices(raw, model));
            }
        }

        voices.AddRange(await LoadCustomAsync(model, ct));
        voices = voices.DistinctBy(v => v.Id).ToList();
        return voices.Count > 0 ? voices : [new VoiceInfo("", "Default voice", "The model's default; OpenRouter lists no voices for it")];
    }

    /// <summary>Adds a voice by id (or a fish.audio voice link containing the id).</summary>
    public async Task<VoiceInfo> AddCustomVoiceAsync(string model, string idOrLink, string? name, CancellationToken ct = default)
    {
        var id = ExtractId(idOrLink) ?? throw new ArgumentException("Paste a voice id, or a fish.audio voice link such as fish.audio/m/<id>.");
        var voice = new VoiceInfo(id, string.IsNullOrWhiteSpace(name) ? null : name.Trim(), "added by you");
        var list = (await LoadCustomAsync(model, ct)).Where(v => v.Id != id).Append(voice).ToList();
        Directory.CreateDirectory(ModelDir(model));
        await File.WriteAllTextAsync(CustomFile(model), System.Text.Json.JsonSerializer.Serialize(list), ct);
        return voice;
    }

    private async Task<List<VoiceInfo>> LoadCustomAsync(string model, CancellationToken ct)
    {
        var file = CustomFile(model);
        if (!File.Exists(file))
        {
            return [];
        }
        return System.Text.Json.JsonSerializer.Deserialize<List<VoiceInfo>>(await File.ReadAllTextAsync(file, ct)) ?? [];
    }

    private string CustomFile(string model) => Path.Combine(ModelDir(model), "custom-voices.json");

    /// <summary>A 32-character hex id on its own or inside a fish.audio URL; otherwise any plain token.</summary>
    internal static string? ExtractId(string input)
    {
        var text = input.Trim();
        var hex = System.Text.RegularExpressions.Regex.Match(text, "[0-9a-fA-F]{32}");
        if (hex.Success)
        {
            return hex.Value.ToLowerInvariant();
        }
        return text.Length is > 0 and <= 100 && !text.Contains(' ') && !text.Contains('/') ? text : null;
    }

    public string SamplePath(string model, string voiceId) =>
        Path.Combine(ModelDir(model), "samples", Safe(string.IsNullOrEmpty(voiceId) ? "default" : voiceId) + ".mp3");

    public bool HasSample(string model, string voiceId) => File.Exists(SamplePath(model, voiceId));

    /// <summary>Returns the stored sample, recording it first only if it does not exist yet.</summary>
    public async Task<(string Path, bool Recorded)> EnsureSampleAsync(string model, string voiceId, CancellationToken ct = default)
    {
        var path = SamplePath(model, voiceId);
        if (File.Exists(path))
        {
            return (path, false);
        }

        var gate = _locks.GetOrAdd(path, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct);
        try
        {
            if (File.Exists(path))
            {
                return (path, false);
            }
            var speech = await client.SpeechAsync(model, SampleText, string.IsNullOrEmpty(voiceId) ? null : voiceId, ct);
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
            var temp = path + ".tmp";
            await File.WriteAllBytesAsync(temp, speech.Bytes, ct);
            File.Move(temp, path, overwrite: true);
            return (path, true);
        }
        finally
        {
            gate.Release();
        }
    }

    private string ModelDir(string model) => Path.Combine(DataDir, "voices", Safe(model));

    private static string Safe(string s) =>
        string.Concat(s.Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' or '.' ? c : '_'));

    /// <summary>
    /// Reads the voice enum for one model from GET /audio/speech/models:
    /// { data: [ { id, output_modalities: [ { supported_parameters: { voice: { type: "enum", values: [...] } } } ] } ] }.
    /// A ":free" or other variant suffix on the model id is ignored when matching.
    /// </summary>
    public static List<VoiceInfo> ParseVoices(string json, string model)
    {
        var baseId = model.Split(':')[0];
        var found = new List<VoiceInfo>();
        if (JsonNode.Parse(json)?["data"] is not JsonArray models)
        {
            return found;
        }
        foreach (var entry in models)
        {
            var id = Text(entry?["id"]);
            if (id is null || !(id == model || id.Split(':')[0] == baseId))
            {
                continue;
            }
            foreach (var voiceParam in FindVoiceParams(entry))
            {
                if (voiceParam["values"] is not JsonArray values)
                {
                    continue;
                }
                foreach (var value in values)
                {
                    switch (value)
                    {
                        case JsonValue v when v.TryGetValue<string>(out var s):
                            found.Add(new VoiceInfo(s, s, null));
                            break;
                        case JsonObject o when (Text(o["id"]) ?? Text(o["value"]) ?? Text(o["name"])) is { } vid:
                            var details = string.Join(", ", new[] { "gender", "language", "accent", "description" }
                                .Select(k => Text(o[k])).Where(t => !string.IsNullOrWhiteSpace(t)));
                            found.Add(new VoiceInfo(vid, Text(o["name"]) ?? vid, details.Length > 0 ? details : null));
                            break;
                    }
                }
            }
        }
        return found.DistinctBy(v => v.Id).ToList();

        static IEnumerable<JsonObject> FindVoiceParams(JsonNode? node)
        {
            if (node is JsonObject obj)
            {
                foreach (var (key, value) in obj)
                {
                    if (key == "voice" && value is JsonObject voice)
                    {
                        yield return voice;
                    }
                    foreach (var nested in FindVoiceParams(value))
                    {
                        yield return nested;
                    }
                }
            }
            else if (node is JsonArray array)
            {
                foreach (var child in array)
                {
                    foreach (var nested in FindVoiceParams(child))
                    {
                        yield return nested;
                    }
                }
            }
        }

    }

    private static string? Text(JsonNode? n) => n is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
}
