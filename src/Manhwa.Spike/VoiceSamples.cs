using System.Net;
using System.Text;
using System.Text.Json.Nodes;

namespace Manhwa.Spike;

public sealed record VoiceInfo(string Id, string? Name, string? Details);

/// <summary>
/// Lists the voices OpenRouter offers for a speech model and records a short sample of each,
/// plus an index.html page to listen to them side by side.
/// </summary>
public static class VoiceSamples
{
    public const string SampleText =
        "He was the best pilot the fleet ever had. Then he lost everything. [excited] Tonight, he gets one last chance.";

    public static async Task<int> RunAsync(OpenRouterClient client, string model, string outDir, int maxVoices)
    {
        Directory.CreateDirectory(outDir);
        Console.WriteLine($"Voices for {model}");

        var raw = await client.GetSpeechModelInfoAsync(model);
        if (raw is not null)
        {
            await File.WriteAllTextAsync(Path.Combine(outDir, "voices.json"), raw);
        }
        var voices = raw is null ? [] : FindVoices(JsonNode.Parse(raw));
        if (voices.Count == 0)
        {
            Console.WriteLine("  OpenRouter returned no voice list" + (raw is null ? "." : "; see voices.json.") +
                              " Recording the model's default voice only.");
            voices = [new VoiceInfo("", "Default voice", null)];
        }
        Console.WriteLine($"  {voices.Count} voices found; recording up to {maxVoices}.");

        var made = new List<(VoiceInfo Voice, string File)>();
        foreach (var voice in voices.Take(maxVoices))
        {
            var label = voice.Name ?? voice.Id;
            var file = $"{Safe(string.IsNullOrEmpty(voice.Id) ? "default" : voice.Id)}.mp3";
            try
            {
                var speech = await client.SpeechAsync(model, SampleText, string.IsNullOrEmpty(voice.Id) ? null : voice.Id);
                await File.WriteAllBytesAsync(Path.Combine(outDir, file), speech.Bytes);
                made.Add((voice, file));
                Console.WriteLine($"  {label}: ok ({speech.Elapsed.TotalSeconds:0.0}s)");
            }
            catch (OpenRouterException ex) when (ex.Status == 429)
            {
                Console.WriteLine("  Rate limit reached (free models allow 20 a minute, 50 a day under $10 of credits). Stopping.");
                break;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"  {label}: failed, {ex.Message}");
            }
        }

        var html = Path.Combine(outDir, "index.html");
        await File.WriteAllTextAsync(html, BuildPage(model, made));
        Console.WriteLine($"\nOpen {html} to listen. Then set VOICE to the id you like, e.g. $env:VOICE=\"{made.FirstOrDefault().Voice?.Id}\"");
        return made.Count > 0 ? 0 : 2;
    }

    /// <summary>The discovery response shape is not documented, so search it for any "voices" array.</summary>
    private static List<VoiceInfo> FindVoices(JsonNode? node)
    {
        var found = new List<VoiceInfo>();
        Walk(node, found);
        return found.DistinctBy(v => v.Id).ToList();

        static void Walk(JsonNode? n, List<VoiceInfo> found)
        {
            if (n is JsonObject obj)
            {
                foreach (var (key, value) in obj)
                {
                    if (key.Equals("voices", StringComparison.OrdinalIgnoreCase) && value is JsonArray arr)
                    {
                        foreach (var item in arr)
                        {
                            if (ToVoice(item) is { } v)
                            {
                                found.Add(v);
                            }
                        }
                    }
                    else
                    {
                        Walk(value, found);
                    }
                }
            }
            else if (n is JsonArray array)
            {
                foreach (var child in array)
                {
                    Walk(child, found);
                }
            }
        }

        static VoiceInfo? ToVoice(JsonNode? item)
        {
            if (item is JsonValue v && v.TryGetValue<string>(out var s))
            {
                return new VoiceInfo(s, null, null);
            }
            if (item is not JsonObject o)
            {
                return null;
            }
            var id = Text(o["id"]) ?? Text(o["voice_id"]) ?? Text(o["voice"]) ?? Text(o["name"]);
            if (id is null)
            {
                return null;
            }
            var details = string.Join(", ", new[] { "gender", "language", "languages", "accent", "age", "description", "style" }
                .Select(k => o[k] switch
                {
                    JsonArray a => string.Join("/", a.Select(Text).Where(t => t is not null)),
                    var x => Text(x),
                })
                .Where(t => !string.IsNullOrWhiteSpace(t)));
            return new VoiceInfo(id, Text(o["name"]) ?? Text(o["display_name"]), details.Length > 0 ? details : null);
        }

        static string? Text(JsonNode? n) => n is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
    }

    private static string BuildPage(string model, List<(VoiceInfo Voice, string File)> made)
    {
        var sb = new StringBuilder();
        sb.Append("<!DOCTYPE html><html><head><meta charset=\"utf-8\"><title>Voice samples</title>")
          .Append("<style>body{font-family:system-ui,sans-serif;max-width:760px;margin:32px auto;padding:0 16px}")
          .Append("table{border-collapse:collapse;width:100%}td,th{padding:8px;border-bottom:1px solid #ddd;text-align:left}")
          .Append("code{background:#f2f2f2;padding:2px 4px}</style></head><body>")
          .Append("<h1>Voice samples: ").Append(WebUtility.HtmlEncode(model)).Append("</h1>")
          .Append("<p>").Append(WebUtility.HtmlEncode(SampleText)).Append("</p>")
          .Append("<table><tr><th>Voice</th><th>Details</th><th>Listen</th><th>Id for VOICE</th></tr>");
        foreach (var (voice, file) in made)
        {
            sb.Append("<tr><td>").Append(WebUtility.HtmlEncode(voice.Name ?? voice.Id)).Append("</td><td>")
              .Append(WebUtility.HtmlEncode(voice.Details ?? "")).Append("</td><td><audio controls preload=\"none\" src=\"")
              .Append(WebUtility.HtmlEncode(file)).Append("\"></audio></td><td><code>")
              .Append(WebUtility.HtmlEncode(voice.Id)).Append("</code></td></tr>");
        }
        sb.Append("</table></body></html>");
        return sb.ToString();
    }

    private static string Safe(string s) =>
        string.Concat(s.Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' or '.' ? c : '_'));
}
