using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Manhwa.Core.Studio;

/// <summary>What happened in the earlier season(s) of a sequel: shown to the creator and given to the planner and writer.</summary>
public sealed class Previously
{
    /// <summary>The story this one continues.</summary>
    public string SourceId { get; set; } = "";
    public string SourceTitle { get; set; } = "";

    /// <summary>The season this story is (2 for the first sequel); the recap covers the season before it.</summary>
    public int Season { get; set; } = 2;

    /// <summary>A plain recap of the earlier season, editable by the creator.</summary>
    public string Recap { get; set; } = "";

    /// <summary>Lasting facts from the earlier season(s) that this season must stay consistent with.</summary>
    public List<string> Facts { get; set; } = [];

    /// <summary>
    /// The block for the planner (outline, revise, detail). Empty when there is nothing to tell. The earlier season is all
    /// in the past, so it can be shown in full without breaking the no-future-knowledge rule.
    /// </summary>
    public string PlannerBlock()
    {
        if (string.IsNullOrWhiteSpace(Recap) && Facts.Count == 0)
        {
            return "";
        }
        var b = new StringBuilder($"\n\nPREVIOUSLY (season {Season - 1}, \"{SourceTitle}\")\n");
        b.Append($"This story is season {Season}: it continues directly from the season below. Stay consistent with every " +
                 "fact listed. Do not re-tell the earlier season at length; at most a short reminder in the opening, then move " +
                 "the story forward with new conflict, stakes and growth.\n");
        if (!string.IsNullOrWhiteSpace(Recap))
        {
            b.Append($"Recap: {Recap.Trim()}\n");
        }
        if (Facts.Count > 0)
        {
            b.Append("Facts established so far:\n").Append(string.Join("\n", Facts.Select(f => $"- {f}")));
        }
        return b.ToString().TrimEnd();
    }

    /// <summary>The block for the episode writer: the recap and facts from last season, all of it already in the past.</summary>
    public string WriterBlock()
    {
        if (string.IsNullOrWhiteSpace(Recap) && Facts.Count == 0)
        {
            return "";
        }
        var b = new StringBuilder($"\n\nPREVIOUSLY (season {Season - 1}; all of this already happened, so it is fine to refer to)\n");
        if (!string.IsNullOrWhiteSpace(Recap))
        {
            b.Append($"Recap: {Recap.Trim()}\n");
        }
        if (Facts.Count > 0)
        {
            b.Append("Facts from last season (stay consistent with every one of them, and if one changes, show why on the page):\n")
             .Append(string.Join("\n", Facts.Select(f => $"- (last season) {f}")));
        }
        b.Append("\nDo not re-tell last season; this season tells new events.");
        return b.ToString().TrimEnd();
    }
}

/// <summary>Starts the next season of a story: same world, cast in their latest look, and a recap of what happened.</summary>
public static partial class Sequel
{
    /// <summary>
    /// Creates a new story continuing an existing one. Settings, styles and characters (with their pictures) are carried
    /// over; each character starts with their look from the end of the source story, so their latest development stage
    /// becomes their base description. Episodes, the final video, the plan, the bible and spend are not copied: the
    /// bible and plan are summed up in <see cref="Project.Previously"/> instead. No model call, so it costs nothing.
    /// </summary>
    public static async Task<Project> StartSequelAsync(this ProjectStore store, string id, CancellationToken ct = default)
    {
        var source = await store.GetAsync(id, ct) ?? throw new KeyNotFoundException($"Project {id} not found.");
        var season = (source.Previously?.Season ?? 1) + 1;
        var title = NextTitle(source.Title, ref season);
        var created = await store.CreateAsync(title, ct);

        // Deep copies, so the source is never changed.
        var styles = Clone(source.Styles);
        var characters = Clone(source.Characters);
        var files = styles.Select(s => s.SampleFile).ToList();
        foreach (var c in characters)
        {
            if (c.StageAt(int.MaxValue) is { } latest)
            {
                var changes = latest.Changes.Trim().TrimEnd('.');
                c.Traits = string.IsNullOrWhiteSpace(c.Traits) ? changes : $"{c.Traits.Trim().TrimEnd('.', ',')}, {changes}";
                if (latest.PortraitFile is { } stagePortrait && File.Exists(store.FilePath(id, stagePortrait)))
                {
                    c.PortraitFile = stagePortrait;
                    c.PortraitApproved = true;
                    // The sheets show the starting look.
                    c.ClearSheets();
                }
            }
            c.Stages = [];
            files.AddRange([c.PortraitFile, c.TurnaroundFile, c.ExpressionSheetFile, c.PoseSheetFile, c.OutfitSheetFile, .. c.Views.Values]);
        }
        foreach (var name in files.OfType<string>().Distinct())
        {
            var from = store.FilePath(id, name);
            if (File.Exists(from))
            {
                File.Copy(from, store.FilePath(created.Id, name), overwrite: true);
            }
        }

        var ending = source.Arc?.Ending.Trim() is { Length: > 0 } e ? e : null;
        return await store.UpdateAsync(created.Id, p =>
        {
            p.Genre = source.Genre;
            p.Content = Clone(source.Content);
            p.NarrationStyle = source.NarrationStyle;
            p.WordsPerPanel = source.WordsPerPanel;
            p.TargetMinutes = source.TargetMinutes;
            p.KeyScene = source.KeyScene;
            p.BurnCaptions = source.BurnCaptions;
            p.Styles = styles;
            p.ChosenStyle = source.ChosenStyle;
            p.Characters = characters;
            p.Premise = $"Season {season}. " +
                        (ending is null ? $"Picks up after the end of \"{source.Title}\"." : $"Picks up after: {ending}") +
                        " (Rewrite this: what is this season about?)";
            p.Previously = new Previously
            {
                SourceId = source.Id,
                SourceTitle = source.Title,
                Season = season,
                Recap = Recap(source),
                Facts = Facts(source),
            };
        }, ct);
    }

    /// <summary>"Title: Season 2", or "Title: Season N+1" when the title already ends with "Season N".</summary>
    public static string NextTitle(string title, ref int season)
    {
        var m = SeasonSuffix().Match(title.Trim());
        if (m.Success && int.TryParse(m.Groups[2].Value, out var n))
        {
            season = Math.Max(season, n + 1);
            var name = m.Groups[1].Value.Trim();
            return name.Length == 0 ? $"Season {season}" : $"{name}: Season {season}";
        }
        return $"{title.Trim()}: Season {season}";
    }

    /// <summary>A plain recap from the plan: logline, each part's title and one-line outline, and the ending.</summary>
    public static string Recap(Project source)
    {
        if (source.Arc is not { } arc)
        {
            return source.Premise.Trim();
        }
        var lines = new List<string>();
        if (!string.IsNullOrWhiteSpace(arc.Logline))
        {
            lines.Add(arc.Logline.Trim());
        }
        lines.AddRange(arc.Parts.Select((x, i) =>
        {
            var line = x.Outline.Trim().Length > 0 ? x.Outline.Trim() : x.Summary.Trim();
            return $"Part {i + 1}, {x.Title.Trim()}: {line}";
        }));
        if (!string.IsNullOrWhiteSpace(arc.Ending))
        {
            lines.Add($"Ending: {arc.Ending.Trim()}");
        }
        return string.Join("\n", lines);
    }

    /// <summary>The source's own earlier-season facts, then its story bible in part order, without repeats.</summary>
    public static List<string> Facts(Project source) =>
        (source.Previously?.Facts ?? [])
            .Concat(source.Bible.OrderBy(kv => kv.Key).SelectMany(kv => kv.Value))
            .Select(f => f.Trim())
            .Where(f => f.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    private static T Clone<T>(T value) =>
        JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(value, ProjectStore.Json), ProjectStore.Json)!;

    // "Name: Season 3", "Name - Season 3", "Name Season 3"
    [GeneratedRegex(@"^(.*?)[\s:\-–—]*\bSeason\s+(\d+)$", RegexOptions.IgnoreCase)]
    private static partial Regex SeasonSuffix();
}
