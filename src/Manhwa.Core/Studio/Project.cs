using System.Text.Json.Serialization;

namespace Manhwa.Core.Studio;

/// <summary>One story (series). Saved as data/projects/{id}/project.json with its images, audio and video beside it.</summary>
public sealed class Project
{
    public string Id { get; set; } = "";

    /// <summary>The account that owns this story; only they can see it. Null for stories made before accounts.</summary>
    public string? OwnerId { get; set; }
    public string Title { get; set; } = "Untitled story";
    public string Genre { get; set; } = "Sci-fi action";
    public string Premise { get; set; } = "";
    public string NarrationStyle { get; set; } = "Hype recap";

    /// <summary>YouTube-safe by default; mature options when switched off.</summary>
    public ContentSettings Content { get; set; } = new();
    public int TargetMinutes { get; set; } = 10;
    public int WordsPerPanel { get; set; } = 22;

    /// <summary>A scene from the story, drawn in every style sample so samples differ only in style.</summary>
    public string? KeyScene { get; set; }

    /// <summary>The story plan from the planning model, editable before any episode is written.</summary>
    public StoryArc? Arc { get; set; }

    public List<StyleOption> Styles { get; set; } = [];
    public int? ChosenStyle { get; set; }
    public List<Character> Characters { get; set; } = [];
    public Episode? Episode { get; set; }

    /// <summary>Episodes made one arc part at a time, keyed by part number (1-based).</summary>
    public Dictionary<int, Episode> PartEpisodes { get; set; } = [];

    /// <summary>The finished parts joined into one upload, with chapters, title, description and thumbnail.</summary>
    public FinalCut? Final { get; set; }

    /// <summary>
    /// Story bible: facts established by each written part (key = part, 1-based), such as names, ranks, powers, items and
    /// who knows what. The writer gets the facts from earlier parts only, so later parts stay consistent without
    /// knowing the future.
    /// </summary>
    public Dictionary<int, List<string>> Bible { get; set; } = [];

    /// <summary>Making every unfinished part in a row, pausing at the daily voice limit.</summary>
    public PartQueue? Queue { get; set; }

    /// <summary>
    /// Main characters speak short quoted lines in their own voices; the narrator reads the rest. Applies to panels
    /// written after it is switched on.
    /// </summary>
    public bool CharacterVoices { get; set; }

    /// <summary>Burn captions into videos (they always come as an SRT file for YouTube too).</summary>
    public bool BurnCaptions { get; set; }

    /// <summary>The editor's latest notes on the outline. Advice only: nothing changes until the creator applies a note.</summary>
    public ArcReview? Review { get; set; }

    /// <summary>How the narrator says names and made-up words. Applied only to the text sent to the voice model.</summary>
    public List<Pronunciation> Pronunciations { get; set; } = [];

    /// <summary>For a sequel ("Season 2"): what happened before, given to the planner and the writer. Null for a first season.</summary>
    public Previously? Previously { get; set; }

    /// <summary>Earlier versions of the arc, newest first, for undo.</summary>
    public List<StoryArc> ArcHistory { get; set; } = [];
    public decimal SpentUsd { get; set; }

    /// <summary>Most to spend on this story, in dollars. Null means no budget.</summary>
    public decimal? BudgetUsd { get; set; }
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

    /// <summary>Hairstyle, e.g. "Short and neat", "Fade", "Ponytail" or "Bald". Stated in every picture so hair isn't messy by default. Empty for characters made before this existed.</summary>
    public string HairStyle { get; set; } = "";
    public string EyeColour { get; set; } = "Brown";
    public int HeightCm { get; set; } = 175;
    public string BodyStyle { get; set; } = "Athletic";
    public string Traits { get; set; } = "";

    /// <summary>
    /// The few details that identify the character in every view, with one-sided ones given by the character's own left
    /// or right, e.g. "silver hoop earring in left ear only, scar across right cheek". Checked on every turnaround view.
    /// </summary>
    public string KeyDetails { get; set; } = "";
    public string Outfit { get; set; } = "";

    /// <summary>Colour swatches read from the accepted portrait (hair, skin, eyes, outfit), repeated in sheet prompts.</summary>
    public List<Swatch> Palette { get; set; } = [];
    public string? PortraitFile { get; set; }
    public bool PortraitApproved { get; set; }

    /// <summary>Voice id for this character's spoken lines when character voices are on; null means the narrator says them.</summary>
    public string? Voice { get; set; }

    /// <summary>Extra outfits for the story's scenes (the everyday outfit is <see cref="Outfit"/>).</summary>
    public List<OutfitOption> Outfits { get; set; } = [];

    /// <summary>
    /// Turnaround views drawn one at a time from the full-body portrait (the front view), keyed "threequarter", "side"
    /// and "back", so a wrong view can be redrawn on its own.
    /// </summary>
    public Dictionary<string, string> Views { get; set; } = [];

    /// <summary>Front, three-quarter, side and back side by side with the palette swatches; sent with this character to panels.</summary>
    public string? TurnaroundFile { get; set; }

    /// <summary>Six head-and-shoulders expressions.</summary>
    public string? ExpressionSheetFile { get; set; }

    /// <summary>Four full-body action poses (older stories: turnaround, expressions and poses on one page).</summary>
    public string? PoseSheetFile { get; set; }

    /// <summary>Character sheet page 2: the same character full body in each outfit, left to right.</summary>
    public string? OutfitSheetFile { get; set; }

    /// <summary>How the character's look changes over the story, in story order.</summary>
    public List<CharacterStage> Stages { get; set; } = [];

    /// <summary>Forgets every sheet drawn from the portrait (they must be redrawn from a new one).</summary>
    public void ClearSheets()
    {
        Views = [];
        TurnaroundFile = null;
        ExpressionSheetFile = null;
        PoseSheetFile = null;
        OutfitSheetFile = null;
        Palette = [];
    }

    /// <summary>The latest stage reached by a story part (1-based), or null for the starting look.</summary>
    public CharacterStage? StageAt(int part) =>
        Stages.Where(s => s.FromPart <= part && !string.IsNullOrWhiteSpace(s.Changes)).MaxBy(s => s.FromPart);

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

    /// <summary>The hair as image prompts state it: style first, tidy unless a messy style was chosen.</summary>
    private string Hair
    {
        get
        {
            var style = (HairStyle ?? "").Trim();
            var colour = HairColour.Trim().ToLowerInvariant();
            if (style.Length == 0)
            {
                return $"{colour} hair";
            }
            if (style.Equals("Bald", StringComparison.OrdinalIgnoreCase) || style.Contains("shaved head", StringComparison.OrdinalIgnoreCase))
            {
                return "completely bald, clean-shaven head with no hair";
            }
            var tidy = style.Contains("messy", StringComparison.OrdinalIgnoreCase) || style.Contains("spiky", StringComparison.OrdinalIgnoreCase)
                ? ""
                : ", neatly styled and tidy";
            return $"{colour} hair in a {style.ToLowerInvariant()} hairstyle{tidy}";
        }
    }

    /// <summary>The fixed visual description repeated in every image prompt for this character.</summary>
    public string Describe() => Describe(Outfit);

    /// <summary>The visual description with a given outfit.</summary>
    public string Describe(string? outfit) => $"{Name}: {Look(outfit)}";

    /// <summary>
    /// The look alone, without the name, for image prompts: image providers block famous character and real-person
    /// names, and the reference portraits already carry identity.
    /// </summary>
    public string Look() => Look(Outfit);

    public string Look(string? outfit) =>
        $"a {Age}-year-old {Race} {Sex.ToLowerInvariant()}, {HeightWord} ({HeightCm} cm), {BodyStyle.ToLowerInvariant()} build, " +
        $"{Hair}, {EyeColour.ToLowerInvariant()} eyes" +
        (string.IsNullOrWhiteSpace(Traits) ? "" : $", {Traits.Trim()}") +
        (string.IsNullOrWhiteSpace(KeyDetails) ? "" : $", {KeyDetails.Trim()}") +
        (string.IsNullOrWhiteSpace(outfit) ? "" : $", wearing {outfit.Trim()}");
}

public sealed class Swatch
{
    public string Name { get; set; } = "";

    /// <summary>Hex colour, e.g. "#1A1A1A".</summary>
    public string Hex { get; set; } = "";
}

public sealed class StoryArc
{
    public string Logline { get; set; } = "";

    /// <summary>How the story is paced overall: where it is fast or slow, where the big beats land.</summary>
    public string Pacing { get; set; } = "";

    public List<ArcPart> Parts { get; set; } = [];
    public string Ending { get; set; } = "";

    /// <summary>Key reveals, twists, fights and turning points, placed on the timeline.</summary>
    public List<ArcMoment> Moments { get; set; } = [];
    public int PlannedForPanels { get; set; }
    public decimal CostUsd { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>What made this version, shown in the history (e.g. "Revised: make it darker").</summary>
    public string Label { get; set; } = "";

    public DateTimeOffset SavedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class ArcPart
{
    public string Title { get; set; } = "";

    /// <summary>fast, medium or slow.</summary>
    public string Pace { get; set; } = "medium";

    /// <summary>Panels this part gets; the parts add up to the full episode.</summary>
    public int Panels { get; set; }

    /// <summary>Locked parts are left exactly as they are by redrafts, revisions and "add detail to all".</summary>
    public bool Locked { get; set; }

    /// <summary>One-line outline of the part: the structure the creator shapes first.</summary>
    public string Outline { get; set; } = "";

    /// <summary>Detail, added later on request: 2 to 4 sentences.</summary>
    public string Summary { get; set; } = "";

    /// <summary>Key beats, one per line.</summary>
    public string Beats { get; set; } = "";

    /// <summary>The hook or cliffhanger this part ends on.</summary>
    public string EndsOn { get; set; } = "";
}

public sealed class CharacterStage
{
    public string Id { get; set; } = Guid.NewGuid().ToString("n")[..6];
    public string Label { get; set; } = "";

    /// <summary>The story part (1-based) from which this look applies.</summary>
    public int FromPart { get; set; } = 2;

    /// <summary>Visible, lasting changes: body, face, hair, clothing, aura.</summary>
    public string Changes { get; set; } = "";

    public string? PortraitFile { get; set; }
}

public sealed class OutfitOption
{
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
}

public sealed class Episode
{
    /// <summary>"test" (5 panels), "full", or "part" (one arc part).</summary>
    public string Mode { get; set; } = "test";

    /// <summary>The arc part (1-based) for a part episode; 0 otherwise.</summary>
    public int Part { get; set; }

    /// <summary>Narration only: no panel images or video, one MP3 to listen to.</summary>
    public bool AudioOnly { get; set; }

    /// <summary>The voice the narration was recorded with, so a reused story re-records only if the voice changed.</summary>
    public string? Voice { get; set; }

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

    /// <summary>Character check: "", checking, redrawing, done, failed.</summary>
    public string CheckStatus { get; set; } = "";
    public string CheckProgress { get; set; } = "";

    /// <summary>The video was built with captions burned in.</summary>
    public bool CaptionsBurned { get; set; }

    /// <summary>The last failure was OpenRouter's rate limit (HTTP 429), e.g. the free voice model's daily limit.</summary>
    public bool RateLimited { get; set; }

    /// <summary>Panels were changed (text, picture or narration) since the video or MP3 was built.</summary>
    public bool Edited { get; set; }

    public bool IsRunning => Status is not ("done" or "failed");
}

public sealed class EpisodePanel
{
    public string Shot { get; set; } = "medium";
    public List<string> Characters { get; set; } = [];
    public string ImagePrompt { get; set; } = "";
    public string Narration { get; set; } = "";

    /// <summary>Who says each quoted line in <see cref="Narration"/>, in order (character voices). Empty when nobody speaks.</summary>
    public List<string> Speakers { get; set; } = [];
    public string? ImageFile { get; set; }
    public string? AudioFile { get; set; }

    /// <summary>The story part (1-based) the panel belongs to; 0 when written without a plan.</summary>
    public int Part { get; set; }

    /// <summary>The arc beat this panel shows, e.g. "2. He fails the exam", when written from a plan.</summary>
    public string? Beat { get; set; }

    /// <summary>The character check's verdict on this panel; null until checked.</summary>
    public PanelCheck? Check { get; set; }

    /// <summary>How long the panel is on screen (narration plus a short pause), set when the video or MP3 is built.</summary>
    public double? Seconds { get; set; }

    /// <summary>Which outfit (by name) each character wears in this panel.</summary>
    public Dictionary<string, string> Outfits { get; set; } = [];
}

public sealed class FinalCut
{
    /// <summary>building, done, failed; "" before the first build.</summary>
    public string Status { get; set; } = "";
    public string Progress { get; set; } = "";
    public string? Error { get; set; }
    public bool AudioOnly { get; set; }
    public string? VideoFile { get; set; }
    public string? AudioFile { get; set; }
    public double? Seconds { get; set; }

    /// <summary>The arc parts (1-based) included, in order.</summary>
    public List<int> Parts { get; set; } = [];
    public List<Chapter> Chapters { get; set; } = [];

    public string YouTubeTitle { get; set; } = "";
    public string Description { get; set; } = "";
    public string Tags { get; set; } = "";
    public string ThumbnailIdea { get; set; } = "";
    public string ThumbnailText { get; set; } = "";
    public string? ThumbnailFile { get; set; }

    public decimal CostUsd { get; set; }
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }

    public bool IsRunning => Status == "building";
}

public sealed class Chapter
{
    public double Seconds { get; set; }
    public string Title { get; set; } = "";
}

public sealed class PartQueue
{
    /// <summary>running, waiting (paused at a rate limit until ResumeAt), done, stopped, failed.</summary>
    public string Status { get; set; } = "running";
    public bool AudioOnly { get; set; }

    /// <summary>The parts (1-based) to make, in order.</summary>
    public List<int> Parts { get; set; } = [];
    public int Current { get; set; }
    public List<int> Done { get; set; } = [];
    public DateTimeOffset? ResumeAt { get; set; }
    public string Message { get; set; } = "";
    public DateTimeOffset StartedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? FinishedAt { get; set; }
}

public sealed class ArcReview
{
    public string Summary { get; set; } = "";
    public List<ReviewNote> Notes { get; set; } = [];
    public decimal CostUsd { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class ReviewNote
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];

    /// <summary>The part (1-based) the note is about, or 0 for the whole story.</summary>
    public int Part { get; set; }

    /// <summary>pacing, structure, character, setup-payoff, stakes, clarity, other.</summary>
    public string Kind { get; set; } = "other";

    /// <summary>big or small.</summary>
    public string Severity { get; set; } = "small";
    public string Issue { get; set; } = "";
    public string Suggestion { get; set; } = "";

    /// <summary>open, applied, dismissed.</summary>
    public string State { get; set; } = "open";
}

public sealed class ArcMoment
{
    /// <summary>The part (1-based) it happens in.</summary>
    public int Part { get; set; } = 1;

    /// <summary>hook, reveal, twist, fight, romance, loss, power-up, climax, other.</summary>
    public string Kind { get; set; } = "reveal";
    public string Label { get; set; } = "";
}

public sealed class PanelCheck
{
    /// <summary>ok, flagged, or accepted (flagged, but the creator said it's fine).</summary>
    public string Verdict { get; set; } = "ok";
    public string Problem { get; set; } = "";
    public int Score { get; set; }

    /// <summary>The image file this verdict is about, so a redrawn panel counts as unchecked.</summary>
    public string? ImageFile { get; set; }
}
