using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Manhwa.Spike;

public sealed class Story
{
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    [JsonPropertyName("title")] public string Title { get; set; } = "Untitled";
    [JsonPropertyName("style_prefix")] public string StylePrefix { get; set; } = "Full-colour Korean manhwa webtoon art";
    [JsonPropertyName("hero")] public string Hero { get; set; } = "";
    [JsonPropertyName("panels")] public List<Panel> Panels { get; set; } = [];
}

public sealed class Panel
{
    [JsonPropertyName("shot")] public string Shot { get; set; } = "medium";
    [JsonPropertyName("image_prompt")] public string ImagePrompt { get; set; } = "";
    [JsonPropertyName("narration")] public string Narration { get; set; } = "";
}

/// <summary>All settings can be overridden with environment variables of the same name.</summary>
public sealed record Settings(
    string StoryModel,
    string StoryReasoningEffort,
    string ImageModel,
    string VoiceModel,
    string? Voice,
    string AltVoiceModel,
    string? AltVoice,
    double PanelPaddingSeconds,
    string Premise)
{
    public const string NoText =
        "No text, no speech bubbles, no captions, no watermark. Characters fully clothed, neutral camera angle, " +
        "no blood or gore.";

    /// <summary>
    /// Keeps stories inside YouTube's advertiser-friendly guidelines, which judge animation like live action:
    /// https://support.google.com/youtube/answer/6162278
    /// </summary>
    public const string ContentRules =
        "CONTENT RULES: the video must earn full ads under YouTube's advertiser-friendly guidelines, " +
        "which treat animated content like live action. " +
        "Death: implied or off-panel only (a fall, a fading light, a dropped weapon, a reaction shot); never a graphic " +
        "body or lingering on suffering. " +
        "Violence: show action and impact, not injury; no blood pools, gore, dismemberment, exposed wounds or torture; " +
        "never violence against children; never glorify real-world violence. " +
        "Romance: attraction, romance and kissing are fine; no sex acts, not even implied or described in narration " +
        "(cut to the next morning); no nudity; no sexualised framing, poses or outfits; nobody under 18 in any romantic " +
        "or sexual framing. Describe attractive characters tastefully and fully clothed. " +
        "Self-harm and suicide: only indirect references, never shown or described. " +
        "Language: at most occasional mild profanity, never slurs. Drugs: never glamorised. " +
        "The first panel is the hook: build tension or mystery, with no violence or injury.";

    public static Settings FromEnvironment() => new(
        Env("STORY_MODEL") ?? "z-ai/glm-5.3",
        Env("STORY_REASONING_EFFORT") ?? "low",
        Env("IMAGE_MODEL") ?? "black-forest-labs/flux-3-1-image",
        Env("VOICE_MODEL") ?? "fish-audio/s3-pro:free",
        Env("VOICE"),
        Env("ALT_VOICE_MODEL") ?? "qwen/qwen-audio-3.1-tts-flash",
        Env("ALT_VOICE"),
        double.TryParse(Env("PANEL_PADDING_SECONDS"), NumberStyles.Float, CultureInfo.InvariantCulture, out var pad) ? pad : 0.4,
        Env("PREMISE") ?? "A disgraced starship pilot is given one last mission: fly a stolen prototype through a blockade.");

    private static string? Env(string name)
    {
        var value = Environment.GetEnvironmentVariable(name);
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }
}

public sealed class CostLedger
{
    private readonly List<Entry> _entries = [];

    public void Add(string kind, string model, string item, decimal costUsd, TimeSpan elapsed, string notes) =>
        _entries.Add(new Entry(kind, model, item, costUsd, elapsed, notes));

    public void Print()
    {
        foreach (var e in _entries)
        {
            Console.WriteLine($"  {e.Kind,-6} {e.Item,-28} ${e.CostUsd,9:0.0000}  {e.Elapsed.TotalSeconds,5:0.0}s  {e.Notes}");
        }
        Console.WriteLine($"  {"total",-35} ${_entries.Sum(e => e.CostUsd),9:0.0000}");
    }

    public async Task SaveAsync(string path)
    {
        var sb = new StringBuilder("kind,model,item,cost_usd,seconds,notes\n");
        foreach (var e in _entries)
        {
            sb.Append(CultureInfo.InvariantCulture,
                $"{e.Kind},{e.Model},\"{e.Item}\",{e.CostUsd},{e.Elapsed.TotalSeconds:0.00},\"{e.Notes.Replace("\"", "'")}\"\n");
        }
        await File.WriteAllTextAsync(path, sb.ToString());
    }

    private sealed record Entry(string Kind, string Model, string Item, decimal CostUsd, TimeSpan Elapsed, string Notes);
}
