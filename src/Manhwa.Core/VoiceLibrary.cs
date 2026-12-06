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

    /// <summary>Voice list, from the local cache unless <paramref name="refresh"/> is set or none is cached.</summary>
    public async Task<IReadOnlyList<VoiceInfo>> GetVoicesAsync(string model, bool refresh = false, CancellationToken ct = default)
    {
        var file = Path.Combine(ModelDir(model), "voices.json");
        string? raw = null;
        if (!refresh && File.Exists(file))
        {
            raw = await File.ReadAllTextAsync(file, ct);
        }
        else
        {
            raw = await client.GetSpeechModelInfoAsync(model, ct);
            if (raw is not null)
            {
                Directory.CreateDirectory(ModelDir(model));
                await File.WriteAllTextAsync(file, raw, ct);
            }
        }

        var voices = raw is null ? [] : ParseVoices(raw);
        return voices.Count > 0 ? voices : [new VoiceInfo("", "Default voice", "The model's default; OpenRouter listed no voices")];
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

    /// <summary>The discovery response shape is not documented, so search it for any "voices" array.</summary>
    public static List<VoiceInfo> ParseVoices(string json)
    {
        var found = new List<VoiceInfo>();
        Walk(JsonNode.Parse(json), found);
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
}
