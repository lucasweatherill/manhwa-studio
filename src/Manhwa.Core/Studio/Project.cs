using System.Text.Json.Serialization;

namespace Manhwa.Core.Studio;

/// <summary>One story (series). Saved as data/projects/{id}/project.json with its images, audio and video beside it.</summary>
public sealed class Project
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "Untitled story";
    public string Genre { get; set; } = "Sci-fi action";
    public string Premise { get; set; } = "";
    public string NarrationStyle { get; set; } = "Hype recap";
    public int TargetMinutes { get; set; } = 10;
    public int WordsPerPanel { get; set; } = 22;

    /// <summary>A scene from the story, drawn in every style sample so samples differ only in style.</summary>
    public string? KeyScene { get; set; }

    public List<StyleOption> Styles { get; set; } = [];
    public int? ChosenStyle { get; set; }
    public List<Character> Characters { get; set; } = [];
    public Episode? Episode { get; set; }
    public decimal SpentUsd { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    [JsonIgnore]
    public StyleOption? Style => ChosenStyle is { } i && i >= 0 && i < Styles.Count ? Styles[i] : null;

    /// <summary>Panels for a full episode: spoken minutes x 150 words per minute / words per panel.</summary>
    public int FullPanelCount => Math.Max(5, (int)Math.Round(TargetMinutes * 150.0 / Math.Max(5, WordsPerPanel)));
}

public sealed class StyleOption
{
    public string Name { get; set; } = "";
    public string Pitch { get; set; } = "";
    public string Prompt { get; set; } = "";
    public string? SampleFile { get; set; }
}

public sealed class Character
{
    public string Id { get; set; } = Guid.NewGuid().ToString("n")[..8];
    public string Name { get; set; } = "";
    public string Role { get; set; } = "Main character";
    public string Sex { get; set; } = "Male";
    public int Age { get; set; } = 25;
    public string Race { get; set; } = "East Asian";
    public string HairColour { get; set; } = "Black";
    public string EyeColour { get; set; } = "Brown";
    public int HeightCm { get; set; } = 175;
    public string BodyStyle { get; set; } = "Athletic";
    public string Traits { get; set; } = "";
    public string Outfit { get; set; } = "";
    public string? PortraitFile { get; set; }
    public bool PortraitApproved { get; set; }

    /// <summary>Extra outfits for the story's scenes (the everyday outfit is <see cref="Outfit"/>).</summary>
    public List<OutfitOption> Outfits { get; set; } = [];

    /// <summary>Character sheet page 1: turnaround, expressions and poses in the everyday outfit.</summary>
    public string? PoseSheetFile { get; set; }

    /// <summary>Character sheet page 2: the same character full body in each outfit, left to right.</summary>
    public string? OutfitSheetFile { get; set; }

    /// <summary>All outfits, everyday first.</summary>
    [JsonIgnore]
    public IReadOnlyList<OutfitOption> AllOutfits =>
        [new OutfitOption { Name = "Everyday", Description = Outfit }, .. Outfits.Where(o => !string.IsNullOrWhiteSpace(o.Description))];

    /// <summary>The outfit whose name best matches, or null.</summary>
    public OutfitOption? FindOutfit(string? name) =>
        string.IsNullOrWhiteSpace(name)
            ? null
            : AllOutfits.FirstOrDefault(o => o.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase)) ??
              AllOutfits.FirstOrDefault(o => o.Name.Contains(name.Trim(), StringComparison.OrdinalIgnoreCase) ||
                                             name.Contains(o.Name, StringComparison.OrdinalIgnoreCase));

    [JsonIgnore]
    public string HeightWord => HeightCm switch
    {
        < 160 => "short",
        < 178 => "average height",
        < 190 => "tall",
        _ => "very tall",
    };

    /// <summary>The fixed visual description repeated in every image prompt for this character.</summary>
    public string Describe() => Describe(Outfit);

    /// <summary>The visual description with a given outfit.</summary>
    public string Describe(string? outfit) =>
        $"{Name}: {Age}-year-old {Race} {Sex.ToLowerInvariant()}, {HeightWord} ({HeightCm} cm), {BodyStyle.ToLowerInvariant()} build, " +
        $"{HairColour.ToLowerInvariant()} hair, {EyeColour.ToLowerInvariant()} eyes" +
        (string.IsNullOrWhiteSpace(Traits) ? "" : $", {Traits.Trim()}") +
        (string.IsNullOrWhiteSpace(outfit) ? "" : $", wearing {outfit.Trim()}");
}

public sealed class OutfitOption
{
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
}

public sealed class Episode
{
    /// <summary>"test" (5 panels) or "full".</summary>
    public string Mode { get; set; } = "test";

    /// <summary>Narration only: no panel images or video, one MP3 to listen to.</summary>
    public bool AudioOnly { get; set; }

    /// <summary>queued, story, images, voice, video, done, failed.</summary>
    public string Status { get; set; } = "queued";

    public string Progress { get; set; } = "";
    public string? Error { get; set; }
    public string? Title { get; set; }
    public int PanelCount { get; set; }
    public List<EpisodePanel> Panels { get; set; } = [];
    public string? VideoFile { get; set; }
    public double? VideoSeconds { get; set; }
    public string? AudioFile { get; set; }
    public decimal CostUsd { get; set; }
    public DateTimeOffset StartedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? FinishedAt { get; set; }

    public bool IsRunning => Status is not ("done" or "failed");
}

public sealed class EpisodePanel
{
    public string Shot { get; set; } = "medium";
    public List<string> Characters { get; set; } = [];
    public string ImagePrompt { get; set; } = "";
    public string Narration { get; set; } = "";
    public string? ImageFile { get; set; }
    public string? AudioFile { get; set; }

    /// <summary>Which outfit (by name) each character wears in this panel.</summary>
    public Dictionary<string, string> Outfits { get; set; } = [];
}
