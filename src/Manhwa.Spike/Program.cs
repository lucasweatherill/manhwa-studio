// Phase 0 spike: proves the OpenRouter models and the ffmpeg pipeline end to end, and logs real prices.
//
//   1. GLM 5.3 writes a 5-panel micro-story as JSON.
//   2. FLUX 3.1 draws a character anchor, then panel 1 at 1K/2K x fast/quality for comparison,
//      then all 5 panels at 1K fast with the anchor as a reference image.
//   3. Fish Audio S3 Pro (free) voices each panel; Qwen TTS Flash voices panel 1 for comparison.
//   4. ffmpeg turns panels + narration into a 1080p MP4, plus a quality-comparison clip.
//   5. Costs are written to costs.csv and printed.
//
// Usage:  set OPENROUTER_API_KEY, then  dotnet run --project src/Manhwa.Spike -- [output folder] ["story premise"]

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Manhwa.Core;
using Manhwa.Spike;

var apiKey = Environment.GetEnvironmentVariable("OPENROUTER_API_KEY");
if (string.IsNullOrWhiteSpace(apiKey))
{
    Console.Error.WriteLine("Set the OPENROUTER_API_KEY environment variable first.");
    return 1;
}

var settings = Settings.FromEnvironment();

// Voice picker:  dotnet run --project src/Manhwa.Spike -- voices [max voices]
if (args.Length > 0 && args[0].Equals("voices", StringComparison.OrdinalIgnoreCase))
{
    var max = args.Length > 1 && int.TryParse(args[1], out var m) ? m : 12;
    using var voiceClient = new OpenRouterClient(apiKey);
    return await VoiceSamples.RunAsync(voiceClient, settings.VoiceModel, Path.GetFullPath("data"), max);
}

var outDir = Path.GetFullPath(args.Length > 0 && !string.IsNullOrWhiteSpace(args[0])
    ? args[0]
    : Path.Combine("out", DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)));
var premise = args.Length > 1 ? args[1] : settings.Premise;
Directory.CreateDirectory(outDir);
Console.WriteLine($"Output: {outDir}");

var ledger = new CostLedger();
var ffmpeg = new Ffmpeg();
await ffmpeg.EnsureAvailableAsync();
using var openRouter = new OpenRouterClient(apiKey);

try
{
    // 1. Story
    Console.WriteLine($"\n[1/5] Story with {settings.StoryModel}");
    var story = await WriteStoryAsync(openRouter, ledger, settings, premise, outDir);
    Console.WriteLine($"  \"{story.Title}\": {story.Panels.Count} panels");

    // 2. Images
    Console.WriteLine($"\n[2/5] Images with {settings.ImageModel}");
    var anchorPrompt = $"{story.StylePrefix}. Character reference portrait: {story.Hero}. " +
                       "Head and shoulders, facing the viewer, neutral expression, plain light grey background. " +
                       Settings.NoText;
    var anchorPath = Path.Combine(outDir, "anchor-1k-quality.png");
    await DrawAsync(openRouter, ledger, settings, anchorPrompt, "1:1", "1K", "high", null, anchorPath, "anchor 1K quality");
    var anchorRef = "data:image/png;base64," + Convert.ToBase64String(await File.ReadAllBytesAsync(anchorPath));

    var comparePaths = new List<string>();
    foreach (var (res, quality) in new[] { ("1K", "low"), ("1K", "high"), ("2K", "low"), ("2K", "high") })
    {
        var label = $"{res} {(quality == "low" ? "fast" : "quality")}";
        var path = Path.Combine(outDir, $"compare-panel1-{res.ToLowerInvariant()}-{quality}.png");
        await DrawAsync(openRouter, ledger, settings, PanelPrompt(story, 0), "16:9", res, quality, [anchorRef], path,
            $"panel 1 {label}");
        comparePaths.Add(path);
    }

    var panelPaths = new List<string>();
    for (var i = 0; i < story.Panels.Count; i++)
    {
        var path = Path.Combine(outDir, $"panel{i + 1}-1k-low.png");
        if (i == 0)
        {
            File.Copy(comparePaths[0], path, overwrite: true);
        }
        else
        {
            await DrawAsync(openRouter, ledger, settings, PanelPrompt(story, i), "16:9", "1K", "low", [anchorRef], path,
                $"panel {i + 1} 1K fast");
        }
        panelPaths.Add(path);
    }

    // 3. Voice
    Console.WriteLine($"\n[3/5] Voice with {settings.VoiceModel} (and {settings.AltVoiceModel} for comparison)");
    // Voice: VOICE env var, else the one chosen in the web app (data/settings.json), else the first listed.
    var voice = settings.Voice ?? new AppSettingsStore(Path.GetFullPath("data")).Load().Voice
                ?? await DiscoverVoiceAsync(openRouter, settings.VoiceModel, outDir);
    var audioPaths = new List<string>();
    for (var i = 0; i < story.Panels.Count; i++)
    {
        var path = Path.Combine(outDir, $"voice-panel{i + 1}.mp3");
        await SpeakAsync(openRouter, ledger, settings.VoiceModel, story.Panels[i].Narration, voice, path, $"panel {i + 1}");
        audioPaths.Add(path);
    }
    try
    {
        var altVoice = settings.AltVoice ?? await DiscoverVoiceAsync(openRouter, settings.AltVoiceModel, outDir);
        await SpeakAsync(openRouter, ledger, settings.AltVoiceModel, story.Panels[0].Narration, altVoice,
            Path.Combine(outDir, "voice-compare-alt-panel1.mp3"), "panel 1 (comparison voice)");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"  Comparison voice failed, continuing: {ex.Message}");
    }

    // 4. Video
    Console.WriteLine("\n[4/5] Rendering video with ffmpeg");
    var work = Directory.CreateDirectory(Path.Combine(outDir, "work")).FullName;
    var clips = new List<string>();
    var waves = new List<string>();
    for (var i = 0; i < panelPaths.Count; i++)
    {
        var seconds = await ffmpeg.GetDurationSecondsAsync(audioPaths[i]) + settings.PanelPaddingSeconds;
        var clip = Path.Combine(work, $"clip{i + 1}.mp4");
        var wav = Path.Combine(work, $"audio{i + 1}.wav");
        await ffmpeg.StillToClipAsync(panelPaths[i], seconds, clip);
        await ffmpeg.PadAudioAsync(audioPaths[i], seconds, wav);
        clips.Add(clip);
        waves.Add(wav);
        Console.WriteLine($"  panel {i + 1}: {seconds:0.0}s, {story.Panels[i].Narration.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length} words");
    }
    var silentVideo = Path.Combine(work, "video.mp4");
    var narration = Path.Combine(work, "narration.wav");
    await ffmpeg.ConcatAsync(clips, silentVideo);
    await ffmpeg.ConcatAsync(waves, narration);
    var episode = Path.Combine(outDir, "episode-1080p.mp4");
    await ffmpeg.MuxAsync(silentVideo, narration, episode);
    Console.WriteLine($"  {episode} ({await ffmpeg.GetDurationSecondsAsync(episode):0.0}s)");

    // Quality comparison: the same panel at each setting, 4 seconds each, same zoom.
    var compareClips = new List<string>();
    foreach (var path in comparePaths)
    {
        var clip = Path.Combine(work, Path.GetFileNameWithoutExtension(path) + ".mp4");
        await ffmpeg.StillToClipAsync(path, 4, clip);
        compareClips.Add(clip);
    }
    var compare = Path.Combine(outDir, "compare-1k-fast_1k-quality_2k-fast_2k-quality.mp4");
    await ffmpeg.ConcatAsync(compareClips, compare);
    Console.WriteLine($"  {compare}");
}
catch (Exception ex)
{
    Console.Error.WriteLine($"\nStopped: {ex.Message}");
    ledger.Print();
    await ledger.SaveAsync(Path.Combine(outDir, "costs.csv"));
    return 2;
}

// 5. Costs
Console.WriteLine("\n[5/5] Costs");
ledger.Print();
await ledger.SaveAsync(Path.Combine(outDir, "costs.csv"));
return 0;

static string PanelPrompt(Story story, int index)
{
    var p = story.Panels[index];
    return $"{story.StylePrefix}. {p.Shot} shot. {p.ImagePrompt}. The main character is {story.Hero}, " +
           $"matching the reference image. {Settings.NoText}";
}

static async Task<Story> WriteStoryAsync(
    OpenRouterClient client, CostLedger ledger, Settings settings, string premise, string outDir)
{
    const string system =
        "You are a manhwa story planner and narrator for a YouTube recap channel. " +
        "Reply with one JSON object only, no markdown fences, matching exactly this shape: " +
        "{\"title\": string, \"style_prefix\": string, \"hero\": string, \"panels\": " +
        "[{\"shot\": \"wide\"|\"medium\"|\"close-up\", \"image_prompt\": string, \"narration\": string}]}. " +
        "style_prefix: one sentence describing a full-colour Korean manhwa art style suited to the story. " +
        "hero: a fixed visual description of the main character (sex, age, race, hair colour, eye colour, " +
        "height, body style, outfit) reused in every image. " +
        "image_prompt: what is visible in the panel, in English, no dialogue, no text. " +
        "narration: 20 to 25 words of hype-recap narration in present tense, written to be read aloud. " +
        Settings.ContentRules;
    var user = $"Write a 5-panel opening scene for this premise: {premise}";

    var extra = new JsonObject { ["reasoning"] = new JsonObject { ["effort"] = settings.StoryReasoningEffort } };
    var result = await client.ChatAsync(settings.StoryModel, system, user, extra);
    ledger.Add("story", settings.StoryModel, "5-panel scene", result.CostUsd, result.Elapsed,
        $"{result.InputTokens} in / {result.OutputTokens} out tokens");
    await File.WriteAllTextAsync(Path.Combine(outDir, "story.json"), result.Content);

    var json = result.Content;
    var start = json.IndexOf('{');
    var end = json.LastIndexOf('}');
    if (start < 0 || end <= start)
    {
        throw new InvalidOperationException("Story model did not return JSON. See story.json.");
    }
    var story = JsonSerializer.Deserialize<Story>(json[start..(end + 1)], Story.JsonOptions)
                ?? throw new InvalidOperationException("Could not parse story JSON.");
    if (story.Panels.Count == 0)
    {
        throw new InvalidOperationException("Story has no panels. See story.json.");
    }
    return story;
}

static async Task DrawAsync(
    OpenRouterClient client, CostLedger ledger, Settings settings, string prompt, string aspect, string resolution,
    string quality, IReadOnlyList<string>? refs, string path, string label)
{
    var img = await client.ImageAsync(settings.ImageModel, prompt, aspect, resolution, quality, refs);
    await File.WriteAllBytesAsync(path, img.Bytes);
    ledger.Add("image", settings.ImageModel, label, img.CostUsd, img.Elapsed, $"{img.Bytes.Length / 1024} KB {img.MediaType}");
    Console.WriteLine($"  {label}: ${img.CostUsd:0.0000}, {img.Elapsed.TotalSeconds:0.0}s");
}

static async Task SpeakAsync(
    OpenRouterClient client, CostLedger ledger, string model, string text, string? voice, string path, string label)
{
    var speech = await client.SpeechAsync(model, text, voice);
    await File.WriteAllBytesAsync(path, speech.Bytes);
    ledger.Add("voice", model, label, speech.CostUsd ?? 0m, speech.Elapsed,
        $"{text.Length} chars, voice {voice ?? "(default)"}{(speech.CostUsd is null ? ", cost not reported" : "")}");
    Console.WriteLine($"  {label}: {(speech.CostUsd is { } c ? $"${c:0.0000}" : "cost n/a")}, {speech.Elapsed.TotalSeconds:0.0}s");
}

static async Task<string?> DiscoverVoiceAsync(OpenRouterClient client, string model, string outDir)
{
    var info = await client.GetSpeechModelInfoAsync(model);
    if (info is null)
    {
        Console.WriteLine($"  No voice list for {model}; using the model's default voice.");
        return null;
    }
    var file = Path.Combine(outDir, $"voices-{model.Replace('/', '_').Replace(':', '_')}.json");
    await File.WriteAllTextAsync(file, info);

    // Shape is not documented; look for the first "voices" array and take its first id or string.
    var first = FindFirstVoice(JsonNode.Parse(info));
    Console.WriteLine($"  Voice list saved to {Path.GetFileName(file)}; using {first ?? "the default voice"}.");
    return first;

    static string? FindFirstVoice(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var (key, value) in obj)
                {
                    if (key.Equals("voices", StringComparison.OrdinalIgnoreCase) && value is JsonArray { Count: > 0 } arr)
                    {
                        var item = arr[0];
                        if (item is JsonValue v && v.TryGetValue<string>(out var s))
                        {
                            return s;
                        }
                        if (item?["id"] is JsonValue idv && idv.TryGetValue<string>(out var id))
                        {
                            return id;
                        }
                    }
                    var nested = FindFirstVoice(value);
                    if (nested is not null)
                    {
                        return nested;
                    }
                }
                return null;
            case JsonArray array:
                foreach (var child in array)
                {
                    var nested = FindFirstVoice(child);
                    if (nested is not null)
                    {
                        return nested;
                    }
                }
                return null;
            default:
                return null;
        }
    }
}
