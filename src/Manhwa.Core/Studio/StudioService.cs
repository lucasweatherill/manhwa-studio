using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Manhwa.Core.Studio;

public sealed record StudioModels(
    string StoryModel = "z-ai/glm-5.3",
    string StoryReasoningEffort = "low",
    string PlanModel = "anthropic/claude-opus-5.5",
    string ImageModel = "black-forest-labs/flux-3-1-image",
    string VisionModel = "google/gemini-3.1-flash-lite");

/// <summary>All generation steps: style samples, cast, portraits, and the episode pipeline.</summary>
public sealed class StudioService(
    OpenRouterClient client,
    ProjectStore store,
    AppSettingsStore settings,
    Ffmpeg ffmpeg,
    StudioModels models)
{
    public const int MaxCharacters = 10;
    public const int TestPanels = 5;

    private readonly ConcurrentDictionary<string, Task> _episodes = new();

    // ---------- Art style ----------

    public async Task<Project> SuggestStylesAsync(string id, CancellationToken ct = default)
    {
        var p = await Load(id, ct);
        RequirePremise(p);
        var system =
            "You are the art director for a manhwa YouTube channel. Reply with one JSON object only, no markdown: " +
            "{\"key_scene\": string, \"styles\": [{\"name\": string, \"pitch\": string, \"prompt\": string}]} with exactly 4 styles. " +
            "key_scene: one calm establishing moment from the very start of the story, before anything extraordinary happens " +
            "(a place, its mood and lighting, ordinary people), one sentence for an image model. No powers, screens, interfaces, " +
            "monsters or magic, since this image is used as the style reference for every panel. " +
            "styles: 4 clearly different art directions that suit the theme. name: 2 to 4 words. pitch: one short sentence for the creator. " +
            "prompt: a complete art-style description for an image model in 30 to 50 words: line work, colour palette, lighting, " +
            "rendering (cel-shaded, painterly, ink-heavy...), mood, and the manhwa or manga look it resembles. Rendering only: " +
            "no characters, plot, objects, props, screens, interfaces, effects or settings. " +
            Prompts.Rules(p.Content);
        var user = $"Title: {p.Title}\nGenre and themes: {p.Genre}\nNarration style: {p.NarrationStyle}\nPremise: {p.Premise}";
        if (FandomStyles.WorldOf(p.Genre) is { } world)
        {
            var look = FandomStyles.All.TryGetValue(world, out var f) ? f.Look : "the look fans of it would expect";
            system += $" This is fan fiction set in the world of {world}. Make the first style match the source's usual look ({look}) " +
                      "and the other three fitting variations a fan would enjoy. Describe each look in plain visual terms only: never " +
                      "name the franchise, a studio, an artist or a character in a prompt, since image models refuse those.";
        }
        var (json, cost) = await ChatJsonAsync(system, user, ct);

        var styles = (json["styles"] as JsonArray ?? [])
            .Select(s => new StyleOption
            {
                Name = Str(s?["name"]) ?? "Style",
                Pitch = Str(s?["pitch"]) ?? "",
                Prompt = Str(s?["prompt"]) ?? "",
            })
            .Where(s => s.Prompt.Length > 0)
            .Take(4)
            .ToList();
        if (styles.Count == 0)
        {
            throw new InvalidOperationException("The story model returned no styles. Try again.");
        }
        return await store.UpdateAsync(id, x =>
        {
            x.KeyScene = Str(json["key_scene"]) ?? x.Premise;
            x.Styles = styles;
            x.ChosenStyle = null;
            x.SpentUsd += cost;
        }, ct);
    }

    public async Task<Project> DrawStyleSampleAsync(string id, int index, CancellationToken ct = default)
    {
        var p = await Load(id, ct);
        var style = index >= 0 && index < p.Styles.Count ? p.Styles[index] : throw new ArgumentException("No such style.");
        var prompt = $"{style.Prompt}. Scene: {p.KeyScene ?? p.Premise}. {Prompts.Guard(p.Content)}";
        var img = await DrawSafeAsync(p, prompt, "16:9", "1K", "low", null, ct);
        var file = $"style-{index}-{Stamp()}.png";
        await File.WriteAllBytesAsync(store.FilePath(id, file), img.Bytes, ct);
        return await store.UpdateAsync(id, x =>
        {
            x.Styles[index].SampleFile = file;
            x.SpentUsd += img.CostUsd;
        }, ct);
    }

    // ---------- Characters ----------

    public async Task<Project> SuggestCastAsync(string id, CancellationToken ct = default)
    {
        var p = await Load(id, ct);
        RequirePremise(p);
        var room = MaxCharacters - p.Characters.Count;
        if (room <= 0)
        {
            throw new InvalidOperationException($"This story already has {MaxCharacters} main characters.");
        }
        var system =
            "You are a manhwa story planner. Reply with one JSON object only, no markdown: {\"characters\": [{\"name\": string, " +
            "\"role\": string, \"sex\": \"Male\"|\"Female\", \"age\": number, \"race\": string, \"hair_colour\": string, \"hair_style\": string, " +
            "\"eye_colour\": string, \"height_cm\": number, \"body_style\": \"Petite\"|\"Slim\"|\"Average\"|\"Athletic\"|\"Muscular\"|\"Stocky\"|\"Heavy-set\", " +
            "\"traits\": string, \"key_details\": string, \"outfit\": string}]}. " +
            $"Propose 3 to {Math.Min(5, room)} main characters that the story needs. " +
            "outfit: their everyday clothing, designed from the story's setting, era, climate and genre, in one phrase. " +
            "traits: 2 to 4 short visual or personality tags. " +
            "key_details: 1 to 3 distinctive visual details that identify them at a glance, giving the side for anything " +
            "one-sided by the character's own left or right, e.g. \"silver hoop earring in left ear only, thin scar across " +
            "right eyebrow\"; empty if nothing stands out. " +
            "hair_style: one of Bald, Buzz cut, Short and neat, Fade, Undercut, Slicked back, Side part, Curtain bangs, " +
            "Spiky, Messy, Medium length, Long and straight, Long and wavy, Curly, Afro, Ponytail, High ponytail, Bun, Braids, " +
            "Twin tails, Bob, Pixie cut, Dreadlocks; vary them across the cast. " + Prompts.Rules(p.Content);
        var existing = p.Characters.Count == 0 ? "none" : string.Join("; ", p.Characters.Select(c => c.Describe()));
        var user = $"Title: {p.Title}\nGenre and themes: {p.Genre}\nPremise: {p.Premise}\nCharacters already defined: {existing}";
        var (json, cost) = await ChatJsonAsync(system, user, ct);

        var suggested = (json["characters"] as JsonArray ?? []).Select(c => new Character
        {
            Name = Str(c?["name"]) ?? "Unnamed",
            Role = Str(c?["role"]) ?? "Main character",
            Sex = Str(c?["sex"]) ?? "Male",
            Age = Int(c?["age"]) ?? 25,
            Race = Str(c?["race"]) ?? "East Asian",
            HairColour = Str(c?["hair_colour"]) ?? "Black",
            HairStyle = Str(c?["hair_style"]) ?? "Short and neat",
            EyeColour = Str(c?["eye_colour"]) ?? "Brown",
            HeightCm = Math.Clamp(Int(c?["height_cm"]) ?? 175, 140, 210),
            BodyStyle = Str(c?["body_style"]) ?? "Average",
            Traits = Str(c?["traits"]) ?? "",
            KeyDetails = Str(c?["key_details"]) ?? "",
            Outfit = Str(c?["outfit"]) ?? "",
        }).ToList();

        return await store.UpdateAsync(id, x =>
        {
            foreach (var c in suggested)
            {
                if (x.Characters.Count < MaxCharacters &&
                    !x.Characters.Any(e => e.Name.Equals(c.Name, StringComparison.OrdinalIgnoreCase)))
                {
                    x.Characters.Add(c);
                }
            }
            x.SpentUsd += cost;
        }, ct);
    }

    public async Task<Project> DrawPortraitAsync(string id, string characterId, CancellationToken ct = default)
    {
        var p = await Load(id, ct);
        if (p.Style is { SampleFile: null } && p.ChosenStyle is { } chosen)
        {
            // The style sample is the visual reference for every portrait; draw it first if it's missing.
            p = await DrawStyleSampleAsync(id, chosen, ct);
        }
        var style = p.Style ?? throw new InvalidOperationException("Choose an art style first.");
        var c = p.Characters.FirstOrDefault(x => x.Id == characterId) ?? throw new KeyNotFoundException("No such character.");
        decimal cost = 0;

        if (string.IsNullOrWhiteSpace(c.Outfit))
        {
            var (json, outfitCost) = await ChatJsonAsync(
                "Reply with one JSON object only: {\"outfit\": string}. Design this character's everyday outfit from the story's " +
                "setting, era, climate and genre, in one phrase. " + Prompts.Rules(p.Content),
                $"Genre and themes: {p.Genre}\nPremise: {p.Premise}\nCharacter: {c.Describe()}, role: {c.Role}", ct);
            c.Outfit = Str(json["outfit"]) ?? "";
            cost += outfitCost;
        }

        var refs = style.SampleFile is { } sample ? new List<string> { await DataUrl(id, sample, ct) } : null;
        var prompt =
            $"{style.Prompt}. Character reference image of {c.Look()}. {FrontView}" +
            $"{KeyDetailsLine(c)}Drawn in the same art style as the reference image. {SheetRules}{Prompts.Guard(p.Content, c.Age < 18)}";
        var img = await DrawSafeAsync(p, prompt, "3:4", "1K", "high", refs, ct);
        var file = $"portrait-{c.Id}-{Stamp()}.png";
        await File.WriteAllBytesAsync(store.FilePath(id, file), img.Bytes, ct);
        cost += img.CostUsd;

        return await store.UpdateAsync(id, x =>
        {
            if (x.Characters.FirstOrDefault(y => y.Id == characterId) is { } target)
            {
                target.Outfit = c.Outfit;
                target.PortraitFile = file;
                target.PortraitApproved = false;
                // Sheets were drawn from the old portrait.
                target.ClearSheets();
            }
            x.SpentUsd += cost;
        }, ct);
    }

    // ---------- Character sheets ----------

    public const int MaxOutfits = 4;

    /// <summary>Designs extra outfits for the scenes this story needs (battle, formal, casual...). Text only, cheap.</summary>
    public async Task<Project> SuggestOutfitsAsync(string id, string characterId, CancellationToken ct = default)
    {
        var p = await Load(id, ct);
        var c = p.Characters.FirstOrDefault(x => x.Id == characterId) ?? throw new KeyNotFoundException("No such character.");
        var (json, cost) = await ChatJsonAsync(
            "You are a manhwa costume designer. Reply with one JSON object only, no markdown: " +
            "{\"outfits\": [{\"name\": string, \"description\": string}]}. " +
            $"Design {MaxOutfits - 1} more outfits this character will need in the story, besides their everyday outfit, " +
            "for example combat or work gear, formal or ceremonial wear, casual home or sleepwear, a disguise or uniform, " +
            "or a power-up form. Pick what suits the genre, era and the character's role. " +
            "name: 1 to 3 words. description: one visual phrase with garments, colours, materials and accessories, " +
            "distinct in silhouette and colour from the other outfits. " + Prompts.Rules(p.Content),
            $"Genre and themes: {p.Genre}\nPremise: {p.Premise}\nCharacter: {c.Describe()}, role: {c.Role}", ct);
        var outfits = (json["outfits"] as JsonArray ?? [])
            .Select(o => new OutfitOption { Name = Str(o?["name"]) ?? "", Description = Str(o?["description"]) ?? "" })
            .Where(o => o.Name.Length > 0 && o.Description.Length > 0)
            .Take(MaxOutfits - 1)
            .ToList();
        return await store.UpdateAsync(id, x =>
        {
            if (x.Characters.FirstOrDefault(y => y.Id == characterId) is { } target)
            {
                target.Outfits = outfits;
                target.OutfitSheetFile = null;
            }
            x.SpentUsd += cost;
        }, ct);
    }

    // The character sheet follows the usual reference-sheet method: one full-body, neutral, front-facing source image;
    // that image (and later the checked turnaround) is the only character reference; the details that identify the
    // character are repeated in every prompt with left and right spelled out; each sheet holds only a few figures; and
    // a wrong turnaround view is redrawn on its own rather than redrawing the whole sheet.

    private const string FrontView =
        "Full body from head to shoes, standing straight in a relaxed neutral pose, arms at the sides, facing the viewer, " +
        "neutral expression, even soft lighting. The character's left side is on the viewer's right. ";

    private const string SheetRules =
        "Plain light grey background, even lighting. No text, no labels, no captions, no extra characters. ";

    /// <summary>The turnaround views drawn one at a time, with where the character's left and right fall in each.</summary>
    public static readonly IReadOnlyDictionary<string, (string Label, string Prompt)> TurnaroundViews =
        new Dictionary<string, (string, string)>
        {
            ["threequarter"] = ("Three-quarter view",
                "Three-quarter view: the whole body turned 45 degrees towards the viewer's left, head turned the same way, so " +
                "the character's left side is nearer the viewer and their right side is partly hidden. "),
            ["side"] = ("Side view",
                "Side profile view: the whole body facing the viewer's left, so only the character's left side is visible; " +
                "anything on their right side is hidden behind them. "),
            ["back"] = ("Back view",
                "Back view: facing directly away from the viewer, so the back of the head, hair and outfit show, and the " +
                "character's left side is on the viewer's left. "),
        };

    private static string KeyDetailsLine(Character c) =>
        string.IsNullOrWhiteSpace(c.KeyDetails)
            ? ""
            : $"Key details that must be drawn exactly, on the stated side, wherever they are visible: {c.KeyDetails.Trim()}. ";

    private static string PaletteLine(Character c) =>
        c.Palette.Count == 0
            ? ""
            : "Use exactly these colours: " + string.Join(", ", c.Palette.Select(w => $"{w.Name.ToLowerInvariant()} {w.Hex}")) + ". ";

    private static Character RequireAcceptedPortrait(Project p, string characterId)
    {
        var c = p.Characters.FirstOrDefault(x => x.Id == characterId) ?? throw new KeyNotFoundException("No such character.");
        if (c.PortraitFile is null || !c.PortraitApproved)
        {
            throw new InvalidOperationException("Accept a portrait first; the sheet is drawn from it.");
        }
        return c;
    }

    /// <summary>
    /// Reads the character's colours (hair, skin, eyes, main outfit colours) from the accepted portrait with the vision
    /// model, so later sheets repeat exact colours. Returns no swatches if the model's reply can't be read.
    /// </summary>
    private async Task<(List<Swatch> Palette, decimal Cost)> ReadPaletteAsync(string id, Character c, CancellationToken ct)
    {
        try
        {
            var result = await client.ChatWithImagesAsync(models.VisionModel,
                "You pick colour swatches for a character reference sheet. Reply with one JSON object only, no markdown: " +
                "{\"palette\": [{\"name\": string, \"hex\": string}]}. Give 5 to 7 swatches read from the picture: hair, skin, " +
                "eyes, then the main outfit colours and any accent. name: 1 to 3 words. hex: like #1A1A1A.",
                $"Character: {c.Look()}", [await DataUrl(id, c.PortraitFile!, ct)],
                new JsonObject { ["max_tokens"] = 400 }, ct);
            var text = result.Content;
            var a = text.IndexOf('{');
            var b = text.LastIndexOf('}');
            var json = a >= 0 && b > a ? JsonNode.Parse(text[a..(b + 1)]) : null;
            var palette = (json?["palette"] as JsonArray ?? [])
                .Select(n => new Swatch { Name = Str(n?["name"])?.Trim() ?? "", Hex = (Str(n?["hex"]) ?? "").Trim().ToUpperInvariant() })
                .Where(w => w.Name.Length > 0 && System.Text.RegularExpressions.Regex.IsMatch(w.Hex, "^#[0-9A-F]{6}$"))
                .Take(8)
                .ToList();
            return (palette, result.CostUsd);
        }
        catch (Exception e) when (e is OpenRouterException or HttpRequestException or JsonException or InvalidOperationException)
        {
            Console.WriteLine($"  (couldn't read colour swatches from the portrait: {e.Message})");
            return ([], 0);
        }
    }

    /// <summary>
    /// Draws turnaround views (three-quarter, side, back) one at a time from the accepted full-body portrait, then puts
    /// the portrait and the views side by side with the colour swatches. With no view given, draws every view; with a
    /// view and an optional note ("the braid is missing"), redraws just that one.
    /// </summary>
    public async Task<Project> DrawTurnaroundAsync(string id, string characterId, string? view, string? note, CancellationToken ct = default)
    {
        var p = await Load(id, ct);
        var style = p.Style ?? throw new InvalidOperationException("Choose an art style first.");
        var c = RequireAcceptedPortrait(p, characterId);
        if (view is not null && !TurnaroundViews.ContainsKey(view))
        {
            throw new ArgumentException("View must be threequarter, side or back.");
        }
        decimal cost = 0;
        var palette = c.Palette;
        if (palette.Count == 0)
        {
            (palette, var paletteCost) = await ReadPaletteAsync(id, c, ct);
            cost += paletteCost;
            c.Palette = palette;
        }
        // The full-body portrait is the only character reference; it is already in the chosen style.
        var refs = new List<string> { await DataUrl(id, c.PortraitFile!, ct) };
        var fix = string.IsNullOrWhiteSpace(note) ? "" : $"Correction from the last attempt: {note.Trim()}. ";
        var todo = view is null ? TurnaroundViews.Keys.ToList() : [view];
        var drawn = await Task.WhenAll(todo.Select(async v =>
        {
            var prompt =
                $"{style.Prompt}. The same character as the reference image: {c.Look()}. {TurnaroundViews[v].Prompt}" +
                "Full body from head to shoes, standing straight in the same relaxed neutral pose, neutral expression. " +
                "Identical face, hair, body proportions and outfit to the reference image. " +
                $"{KeyDetailsLine(c)}{PaletteLine(c)}{fix}{SheetRules}{Prompts.Guard(p.Content, c.Age < 18)}";
            try
            {
                var img = await WithRetry(() => DrawSafeAsync(p, prompt, "3:4", "1K", "high", refs, ct));
                var file = $"view-{v}-{c.Id}-{Stamp()}.png";
                await File.WriteAllBytesAsync(store.FilePath(id, file), img.Bytes, ct);
                return (View: v, File: (string?)file, img.CostUsd, Error: (string?)null);
            }
            catch (Exception e) when (e is OpenRouterException or HttpRequestException or InvalidOperationException)
            {
                // Keep the views that worked; this one can be redrawn on its own.
                return (View: v, File: null, CostUsd: 0m, Error: e.Message);
            }
        }));
        cost += drawn.Sum(d => d.CostUsd);
        var failed = drawn.Where(d => d.File is null).ToList();
        if (failed.Count == drawn.Length)
        {
            throw new InvalidOperationException(failed[0].Error);
        }

        var views = new Dictionary<string, string>(c.Views);
        foreach (var d in drawn.Where(d => d.File is not null))
        {
            views[d.View] = d.File!;
        }
        var sheet = await StitchTurnaroundAsync(id, c, views, palette);

        var saved = await store.UpdateAsync(id, x =>
        {
            if (x.Characters.FirstOrDefault(y => y.Id == characterId) is { } target && target.PortraitFile == c.PortraitFile)
            {
                target.Palette = palette;
                target.Views = views;
                target.TurnaroundFile = sheet ?? target.TurnaroundFile;
            }
            x.SpentUsd += cost;
        }, ct);
        if (failed.Count > 0)
        {
            throw new InvalidOperationException(
                $"The {string.Join(" and ", failed.Select(f => TurnaroundViews[f.View].Label.ToLowerInvariant()))} couldn't be drawn " +
                $"({failed[0].Error}). The other views were saved; redraw the missing one on its own.");
        }
        return saved;
    }

    /// <summary>Front (the portrait), three-quarter, side and back side by side over the colour swatches; null if ffmpeg fails.</summary>
    private async Task<string?> StitchTurnaroundAsync(string id, Character c, Dictionary<string, string> views, List<Swatch> palette)
    {
        var files = new List<string> { store.FilePath(id, c.PortraitFile!) };
        files.AddRange(TurnaroundViews.Keys.Where(views.ContainsKey).Select(v => store.FilePath(id, views[v])));
        var name = $"turnaround-{c.Id}-{Stamp()}.png";
        try
        {
            await ffmpeg.StitchSheetAsync(files, palette.Select(w => w.Hex).ToList(), store.FilePath(id, name));
            return name;
        }
        catch (Exception e)
        {
            Console.WriteLine($"  (couldn't put the turnaround sheet together: {e.Message})");
            return null;
        }
    }

    /// <summary>
    /// Draws one more sheet from the accepted portrait (and the turnaround, once drawn): "expressions" = six heads,
    /// "poses" = four full-body action poses, "outfits" = full body in every outfit, left to right.
    /// </summary>
    public async Task<Project> DrawSheetAsync(string id, string characterId, string page, CancellationToken ct = default)
    {
        var p = await Load(id, ct);
        var style = p.Style ?? throw new InvalidOperationException("Choose an art style first.");
        var c = RequireAcceptedPortrait(p, characterId);
        // The character images are the only references: the portrait, then the checked turnaround if there is one.
        var refs = new List<string> { await DataUrl(id, c.PortraitFile!, ct) };
        if (c.TurnaroundFile is { } turn && File.Exists(store.FilePath(id, turn)))
        {
            refs.Add(await DataUrl(id, turn, ct));
        }
        var same = refs.Count > 1
            ? "The same person as the reference images (a full-body front view, then a turnaround of front, three-quarter, side and back). "
            : "The same person as the reference image. ";
        var identity = $"{KeyDetailsLine(c)}{PaletteLine(c)}";
        var guard = Prompts.Guard(p.Content, c.Age < 18);

        string prompt;
        switch (page)
        {
            case "expressions":
                prompt =
                    $"{style.Prompt}. Expression sheet of {c.Look()}. {same}Six head-and-shoulders drawings in two rows of " +
                    "three, all facing the viewer, evenly spaced: neutral, smiling, angry, shocked, sad, determined. " +
                    $"Identical face, hair and outfit collar in every drawing. {identity}{SheetRules}{guard}";
                break;
            case "poses":
                prompt =
                    $"{style.Prompt}. Pose sheet of {c.Look()}. {same}Four full-body drawings in one row, evenly spaced, no " +
                    $"overlap, poses that suit their role ({c.Role}): walking, running, a confident standing pose, and a dynamic " +
                    $"signature action pose. Identical face, hair, body proportions and outfit in every drawing. {identity}{SheetRules}{guard}";
                break;
            case "outfits":
                var outfits = c.AllOutfits;
                if (outfits.Count < 2)
                {
                    throw new InvalidOperationException("Add or suggest some outfits first.");
                }
                var list = string.Join("; ", outfits.Select((o, i) => $"{i + 1}) {o.Description}"));
                prompt =
                    $"{style.Prompt}. Outfit sheet: {outfits.Count} full-body front views of the same character standing side by " +
                    $"side, left to right, each wearing a different outfit: {list}. Character: {c.Look(null)}. {same}" +
                    "Identical face, hair and body proportions in every figure, neutral standing pose, evenly spaced. " +
                    $"{KeyDetailsLine(c)}{SheetRules}{guard}";
                break;
            default:
                throw new ArgumentException("Page must be expressions, poses or outfits.");
        }

        var img = await DrawSafeAsync(p, prompt, "16:9", "2K", "high", refs, ct);
        var file = $"sheet-{page}-{c.Id}-{Stamp()}.png";
        await File.WriteAllBytesAsync(store.FilePath(id, file), img.Bytes, ct);
        return await store.UpdateAsync(id, x =>
        {
            if (x.Characters.FirstOrDefault(y => y.Id == characterId) is { } target)
            {
                switch (page)
                {
                    case "expressions": target.ExpressionSheetFile = file; break;
                    case "poses": target.PoseSheetFile = file; break;
                    default: target.OutfitSheetFile = file; break;
                }
            }
            x.SpentUsd += img.CostUsd;
        }, ct);
    }

    /// <summary>Draws how a character looks at a later stage of the story, from their accepted portrait.</summary>
    public async Task<Project> DrawStagePortraitAsync(string id, string characterId, string stageId, CancellationToken ct = default)
    {
        var p = await Load(id, ct);
        var style = p.Style ?? throw new InvalidOperationException("Choose an art style first.");
        var c = p.Characters.FirstOrDefault(x => x.Id == characterId) ?? throw new KeyNotFoundException("No such character.");
        var stage = c.Stages.FirstOrDefault(x => x.Id == stageId) ?? throw new KeyNotFoundException("No such stage.");
        if (c.PortraitFile is null)
        {
            throw new InvalidOperationException("Draw and accept the starting portrait first.");
        }
        var refs = new List<string> { await DataUrl(id, c.PortraitFile, ct) };
        if (style.SampleFile is { } sample)
        {
            refs.Add(await DataUrl(id, sample, ct));
        }
        var prompt =
            $"{style.Prompt}. Character reference portrait of {c.Look()}, later in the story: {stage.Changes}. " +
            "Clearly the same person as the first reference image (same face shape, eye colour and identity), with these changes " +
            $"shown clearly. {FrontView}{KeyDetailsLine(c)}In the art style of the second reference image. " +
            $"{SheetRules}{Prompts.Guard(p.Content, c.Age < 18)}";
        var img = await DrawSafeAsync(p, prompt, "3:4", "1K", "low", refs, ct);
        var file = $"stage-{c.Id}-{stage.Id}-{Stamp()}.png";
        await File.WriteAllBytesAsync(store.FilePath(id, file), img.Bytes, ct);
        return await store.UpdateAsync(id, x =>
        {
            if (x.Characters.FirstOrDefault(y => y.Id == characterId)?.Stages.FirstOrDefault(y => y.Id == stageId) is { } target)
            {
                target.PortraitFile = file;
            }
            x.SpentUsd += img.CostUsd;
        }, ct);
    }

    // ---------- Story arc ----------

    // The arc is built in two stages the creator controls: a short outline first (structure, pacing, one line per
    // part), which they can edit, reorder or revise with notes; then details (summary, beats, hook) added per part.

    private string StoryBrief(Project p)
    {
        var cast = p.Characters.Count == 0
            ? "None yet; invent what the story needs."
            : string.Join("\n", p.Characters.Select(c => $"- {c.Describe(null)} (role: {c.Role})"));
        return $"Title: {p.Title}\nGenre and themes: {p.Genre}\nNarration style: {Prompts.Narration(p.NarrationStyle)}\n" +
               $"Premise: {p.Premise}\nMain characters:\n{cast}" + p.Previously?.PlannerBlock();
    }

    private static string OutlineSchema =>
        "Reply with one JSON object only, no markdown: {\"logline\": string, \"pacing\": string, \"parts\": [{\"title\": string, " +
        "\"pace\": \"fast\"|\"medium\"|\"slow\", \"panels\": number, \"outline\": string}], \"ending\": string, " +
        "\"character_changes\": [{\"character\": string, \"from_part\": number, \"label\": string, \"changes\": string}], " +
        "\"key_moments\": [{\"part\": number, \"kind\": \"hook\"|\"reveal\"|\"twist\"|\"fight\"|\"romance\"|\"loss\"|\"power-up\"|\"climax\"|\"other\", \"label\": string}]}. " +
        "key_moments: the 5 to 12 moments viewers will remember (the hook, big reveals and twists, major fights, losses, " +
        "power-ups, the climax), each with the 1-based part it lands in and a label of 2 to 6 words. " +
        "title: 2 to 5 words. outline: ONE sentence saying what happens in the part. " +
        "pacing: 2 or 3 sentences on the rhythm: where the hook lands (first 3 panels), where it slows or speeds up, where the " +
        "midpoint twist and the climax sit (rough panel numbers). ending: one sentence. " +
        "character_changes: lasting visible changes to a main character's look as the story develops (e.g. lean and plain to " +
        "muscular and striking, a scar, new hair, a transformation); from_part is 1-based; label 2 to 4 words; changes one " +
        "visual phrase of only what is different. An empty list is fine. ";

    private string OutlineRules(Project p, int total, int parts) =>
        $"The story is narrated over about {p.TargetMinutes} minutes (~{p.TargetMinutes * 150:N0} words) as {total} panels of about " +
        $"{p.WordsPerPanel} words each. Use about {parts} broad parts whose panels add up to exactly {total}. Size each part to " +
        "what it carries: do not rush big turns or pad quiet ones. Use the defined characters, and their names, where they fit. " +
        Prompts.Rules(p.Content);

    /// <summary>Stage 1: the planning model (Opus) drafts a short outline only.</summary>
    public async Task<Project> PlanArcAsync(string id, CancellationToken ct = default)
    {
        var p = await Load(id, ct);
        RequirePremise(p);
        var total = p.FullPanelCount;
        var parts = Math.Clamp((int)Math.Round(total / 20.0), 3, 16);
        var system = "You are the head writer of a manhwa recap YouTube channel, outlining one complete story before it is " +
                     "written. Keep it brief: the creator will shape the structure before any detail is added. " +
                     OutlineSchema + OutlineRules(p, total, parts);
        var locked = p.Arc?.Parts.Where(x => x.Locked).ToList() ?? [];
        var user = StoryBrief(p) + (locked.Count == 0 ? "" :
            "\n\nThe creator has LOCKED these parts; include them exactly as given, in a sensible position:\n" +
            string.Join("\n", locked.Select(x => $"- {x.Title} ({x.Panels} panels, {x.Pace}): {OutlineOf(x)}")));
        var (json, cost) = await ChatJsonAsync(system, user, ct, models.PlanModel, maxTokens: 6000);
        return await SaveOutlineAsync(id, json, cost, total, previous: p.Arc, ct, "Before new draft", keepUnchangedDetail: false);
    }

    /// <summary>Stage 1, again: revise the current outline following the creator's notes.</summary>
    public async Task<Project> ReviseArcAsync(string id, string note, CancellationToken ct = default)
    {
        var p = await Load(id, ct);
        var arc = p.Arc ?? throw new InvalidOperationException("Plan an outline first.");
        if (string.IsNullOrWhiteSpace(note))
        {
            throw new ArgumentException("Write what you'd like changed.");
        }
        var total = p.FullPanelCount;
        var current = new JsonObject
        {
            ["logline"] = arc.Logline,
            ["pacing"] = arc.Pacing,
            ["parts"] = new JsonArray(arc.Parts.Select(x => (JsonNode)new JsonObject
            {
                ["title"] = x.Title, ["pace"] = x.Pace, ["panels"] = x.Panels, ["outline"] = OutlineOf(x), ["locked"] = x.Locked,
            }).ToArray()),
            ["ending"] = arc.Ending,
        };
        var system = "You are the head writer of a manhwa recap YouTube channel. The creator has an outline and wants changes. " +
                     "Apply their notes faithfully; keep everything they did not ask to change as it is, including their own edits. " +
                     "Parts marked locked must come back exactly as given (same title, pace, panels and outline), in the same order " +
                     "relative to each other; work the changes around them. " +
                     OutlineSchema + OutlineRules(p, total, arc.Parts.Count);
        var user = $"{StoryBrief(p)}\n\nCURRENT OUTLINE\n{current.ToJsonString()}\n\nCREATOR'S NOTES\n{note.Trim()}";
        var (json, cost) = await ChatJsonAsync(system, user, ct, models.PlanModel, maxTokens: 6000);
        return await SaveOutlineAsync(id, json, cost, total, previous: arc, ct, $"Before revision: {Shorten(note.Trim(), 60)}", keepUnchangedDetail: true);
    }

    /// <summary>Stage 2: adds a summary, beats and closing hook to the chosen parts (all parts without detail if none given).</summary>
    public async Task<Project> DetailArcAsync(string id, IReadOnlyList<int>? partIndexes, CancellationToken ct = default)
    {
        var p = await Load(id, ct);
        var arc = p.Arc ?? throw new InvalidOperationException("Plan an outline first.");
        var targets = (partIndexes is { Count: > 0 }
                ? partIndexes.Where(i => i >= 0 && i < arc.Parts.Count && !arc.Parts[i].Locked)
                : Enumerable.Range(0, arc.Parts.Count).Where(i => !arc.Parts[i].Locked && string.IsNullOrWhiteSpace(arc.Parts[i].Beats)))
            .Distinct().OrderBy(i => i).ToList();
        if (targets.Count == 0)
        {
            throw new InvalidOperationException("Nothing to detail: every unlocked part already has detail. Unlock a part, or pick one to redo.");
        }
        var outline = $"Logline: {arc.Logline}\nPacing: {arc.Pacing}\n" +
                      string.Join("\n", arc.Parts.Select((x, i) =>
                          $"Part {i + 1}: {x.Title} ({x.Panels} panels, {x.Pace} pace). {OutlineOf(x)}" +
                          (i < arc.Parts.Count && !targets.Contains(i) && x.Beats.Length > 0 ? $" Beats: {x.Beats.Replace("\n", "; ")}" : ""))) +
                      $"\nEnding: {arc.Ending}";
        var system =
            "You are the head writer of a manhwa recap YouTube channel. The creator has approved this outline; add detail to the " +
            "parts listed, staying faithful to each part's outline line and to the parts around it. Reply with one JSON object " +
            "only, no markdown: {\"parts\": [{\"part\": number, \"summary\": string, \"beats\": [string], \"ends_on\": string}]}. " +
            "part: the 1-based part number. summary: 2 to 4 sentences on what happens and how the main character changes. " +
            "beats: concrete story beats in order, roughly one per 3 to 6 panels of the part (at least 3). " +
            "ends_on: the hook or cliffhanger into the next part. " + Prompts.Rules(p.Content);
        var user = $"{StoryBrief(p)}\n\nOUTLINE\n{outline}\n\nAdd detail to parts: {string.Join(", ", targets.Select(i => i + 1))}.";
        var (json, cost) = await ChatJsonAsync(system, user, ct, models.PlanModel, maxTokens: Math.Min(16000, 2500 + targets.Count * 900));

        var details = (json["parts"] as JsonArray ?? [])
            .Select(n => (Index: (int.TryParse(n?["part"]?.ToString(), out var k) ? k : 0) - 1, Node: n))
            .Where(x => targets.Contains(x.Index))
            .ToList();
        if (details.Count == 0)
        {
            throw new InvalidOperationException("The planning model returned no detail. Try again.");
        }
        return await store.UpdateAsync(id, x =>
        {
            if (x.Arc is null)
            {
                return;
            }
            Snapshot(x, targets.Count == 1 ? $"Before detail for part {targets[0] + 1}" : "Before adding detail");
            foreach (var (index, node) in details)
            {
                if (index >= x.Arc.Parts.Count)
                {
                    continue;
                }
                var part = x.Arc.Parts[index];
                part.Summary = Str(node?["summary"]) ?? part.Summary;
                part.Beats = string.Join("\n", (node?["beats"] as JsonArray ?? []).Select(Str).OfType<string>());
                part.EndsOn = Str(node?["ends_on"]) ?? part.EndsOn;
            }
            x.Arc.CostUsd += cost;
            x.SpentUsd += cost;
        }, ct);
    }

    /// <summary>Rewrites one part following the creator's note, leaving every other part as it is.</summary>
    public async Task<Project> RevisePartAsync(string id, int index, string note, CancellationToken ct = default)
    {
        var p = await Load(id, ct);
        var arc = p.Arc ?? throw new InvalidOperationException("Plan an outline first.");
        if (index < 0 || index >= arc.Parts.Count)
        {
            throw new ArgumentException("No such part.");
        }
        if (arc.Parts[index].Locked)
        {
            throw new InvalidOperationException("This part is locked. Unlock it to let Opus change it.");
        }
        if (string.IsNullOrWhiteSpace(note))
        {
            throw new ArgumentException("Write what you'd like changed in this part.");
        }
        var target = arc.Parts[index];
        var detailed = !string.IsNullOrWhiteSpace(target.Beats) || !string.IsNullOrWhiteSpace(target.Summary);
        var outline = $"Logline: {arc.Logline}\nPacing: {arc.Pacing}\n" +
                      string.Join("\n", arc.Parts.Select((x, i) =>
                          $"Part {i + 1}{(i == index ? " (THE PART TO REVISE)" : "")}: {x.Title} ({x.Panels} panels, {x.Pace} pace). {OutlineOf(x)}" +
                          (x.Summary.Length > 0 && i != index ? $" Summary: {x.Summary}" : "") +
                          (x.EndsOn.Length > 0 && i != index ? $" Ends on: {x.EndsOn}" : ""))) +
                      $"\nEnding: {arc.Ending}";
        var current = new JsonObject
        {
            ["title"] = target.Title, ["pace"] = target.Pace, ["outline"] = OutlineOf(target),
            ["summary"] = target.Summary, ["beats"] = new JsonArray(target.Beats.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(b => (JsonNode)b!).ToArray()),
            ["ends_on"] = target.EndsOn,
        };
        var system =
            "You are the head writer of a manhwa recap YouTube channel. The creator wants ONE part of the outline changed. " +
            "Apply their note faithfully to that part only; keep whatever they did not ask to change. It must still follow on " +
            "from the part before it and lead into the part after it, which stay exactly as they are. " +
            "Reply with one JSON object only, no markdown: {\"title\": string, \"pace\": \"fast\"|\"medium\"|\"slow\", " +
            "\"outline\": string" + (detailed ? ", \"summary\": string, \"beats\": [string], \"ends_on\": string" : "") + "}. " +
            "title: 2 to 5 words. outline: ONE sentence saying what happens in the part. " +
            (detailed
                ? $"summary: 2 to 4 sentences. beats: concrete story beats in order, roughly one per 3 to 6 of its {target.Panels} panels (at least 3). ends_on: the hook into the next part. "
                : "") +
            Prompts.Rules(p.Content);
        var user = $"{StoryBrief(p)}\n\nOUTLINE\n{outline}\n\nPART {index + 1} AS IT IS NOW\n{current.ToJsonString()}\n\n" +
                   $"CREATOR'S NOTE FOR PART {index + 1}\n{note.Trim()}";
        var (json, cost) = await ChatJsonAsync(system, user, ct, models.PlanModel, maxTokens: 3000);
        return await store.UpdateAsync(id, x =>
        {
            if (x.Arc is null || index >= x.Arc.Parts.Count)
            {
                return;
            }
            Snapshot(x, $"Before revising part {index + 1}: {Shorten(note.Trim(), 50)}");
            var part = x.Arc.Parts[index];
            part.Title = Str(json["title"]) ?? part.Title;
            part.Pace = Str(json["pace"]) is "fast" or "slow" or "medium" ? Str(json["pace"])! : part.Pace;
            part.Outline = Str(json["outline"]) ?? part.Outline;
            if (detailed)
            {
                part.Summary = Str(json["summary"]) ?? part.Summary;
                if (json["beats"] is JsonArray beats && beats.Count > 0)
                {
                    part.Beats = string.Join("\n", beats.Select(Str).OfType<string>());
                }
                part.EndsOn = Str(json["ends_on"]) ?? part.EndsOn;
            }
            x.Arc.CostUsd += cost;
            x.SpentUsd += cost;
        }, ct);
    }

    /// <summary>
    /// The editor: Opus reads the whole plan and gives notes (slow stretches, a weak midpoint, loose threads, setups with no
    /// payoff, flat stakes) without changing anything. The creator chooses which notes to apply.
    /// </summary>
    public async Task<Project> ReviewArcAsync(string id, CancellationToken ct = default)
    {
        var p = await Load(id, ct);
        var arc = p.Arc ?? throw new InvalidOperationException("Plan an outline first.");
        var total = arc.Parts.Sum(x => x.Panels);
        var mins = total * p.WordsPerPanel / 150.0;
        var at = 0;
        var plan = string.Join("\n", arc.Parts.Select((x, i) =>
        {
            var start = at;
            at += x.Panels;
            return $"Part {i + 1}: {x.Title} ({x.Panels} panels, {x.Pace} pace, about minute {start * p.WordsPerPanel / 150.0:0} " +
                   $"to {at * p.WordsPerPanel / 150.0:0}){(x.Locked ? " [locked by the creator]" : "")}. {OutlineOf(x)}" +
                   (x.Summary.Length > 0 ? $"\n  Summary: {x.Summary}" : "") +
                   (x.Beats.Length > 0 ? $"\n  Beats: {x.Beats.Replace("\n", "; ")}" : "") +
                   (x.EndsOn.Length > 0 ? $"\n  Ends on: {x.EndsOn}" : "");
        }));
        var looks = string.Concat(p.Characters.SelectMany(c => c.Stages.Select(st =>
            $"\n- From part {st.FromPart}, {c.Name}: {st.Label} ({st.Changes})")));
        var system =
            "You are a sharp, experienced story editor for a manhwa recap YouTube channel, where viewer retention is everything. " +
            "Review the creator's plan and give notes. Do NOT rewrite the plan. Look for: a slow or saggy stretch; a weak or " +
            "missing hook in the first minute; a soft midpoint; a climax that comes too early or too late; setups that are never " +
            "paid off and payoffs with no setup; loose threads; characters who vanish or change without reason; flat or unclear " +
            "stakes; parts too long or short for what they carry; repetition; and anything confusing. Be specific: name parts " +
            "and beats. Only real problems, most important first; it is fine to say a part works. Reply with one JSON object " +
            "only, no markdown: {\"summary\": string, \"notes\": [{\"part\": number or 0, \"kind\": \"pacing\"|\"structure\"|" +
            "\"character\"|\"setup-payoff\"|\"stakes\"|\"clarity\"|\"other\", \"severity\": \"big\"|\"small\", " +
            "\"issue\": string, \"suggestion\": string}]}. summary: 2 or 3 sentences on what works and the biggest risk. " +
            "part: the 1-based part the note is about, or 0 for the whole story. issue: one or two sentences. suggestion: a " +
            "concrete fix written as an instruction a writer could follow, one or two sentences. 3 to 10 notes. " +
            "Respect locked parts: suggest changes around them, not to them. " + Prompts.Rules(p.Content);
        var user = $"{StoryBrief(p)}\n\nLength: {arc.Parts.Count} parts, {total} panels, about {mins:0} minutes.\n" +
                   $"Logline: {arc.Logline}\nPacing plan: {arc.Pacing}\n\nPLAN\n{plan}\n\nEnding: {arc.Ending}" +
                   (looks.Length > 0 ? $"\n\nPlanned changes in looks:{looks}" : "") +
                   (arc.Moments.Count > 0 ? "\n\nKey moments: " + string.Join("; ", arc.Moments.Select(m => $"part {m.Part} {m.Kind}: {m.Label}")) : "");
        var (json, cost) = await ChatJsonAsync(system, user, ct, models.PlanModel, maxTokens: 4000);
        var notes = (json["notes"] as JsonArray ?? []).Select(n => new ReviewNote
        {
            Part = Math.Clamp(Int(n?["part"]) ?? 0, 0, arc.Parts.Count),
            Kind = Str(n?["kind"]) ?? "other",
            Severity = Str(n?["severity"]) == "big" ? "big" : "small",
            Issue = Str(n?["issue"]) ?? "",
            Suggestion = Str(n?["suggestion"]) ?? "",
        }).Where(n => n.Issue.Length > 0).ToList();
        if (notes.Count == 0 && Str(json["summary"]) is null)
        {
            throw new InvalidOperationException("The editor returned no notes. Try again.");
        }
        return await store.UpdateAsync(id, x =>
        {
            x.Review = new ArcReview { Summary = Str(json["summary"]) ?? "", Notes = notes, CostUsd = cost };
            x.SpentUsd += cost;
        }, ct);
    }

    private static List<ArcMoment> ParseMoments(JsonNode? node, int parts) =>
        (node as JsonArray ?? []).Select(n => new ArcMoment
        {
            Part = Math.Clamp(Int(n?["part"]) ?? 1, 1, Math.Max(1, parts)),
            Kind = Str(n?["kind"]) is { Length: > 0 } k ? k : "other",
            Label = Str(n?["label"]) ?? "",
        }).Where(m => m.Label.Length > 0).OrderBy(m => m.Part).ToList();

    /// <summary>Finds the key moments in the current plan (for plans made before moments existed, or after big edits).</summary>
    public async Task<Project> FindMomentsAsync(string id, CancellationToken ct = default)
    {
        var p = await Load(id, ct);
        var arc = p.Arc ?? throw new InvalidOperationException("Plan an outline first.");
        var plan = string.Join("\n", arc.Parts.Select((x, i) =>
            $"Part {i + 1}: {x.Title}. {OutlineOf(x)}" + (x.Beats.Length > 0 ? $" Beats: {x.Beats.Replace("\n", "; ")}" : "")));
        var system =
            "You mark the key moments on a manhwa story's timeline. Reply with one JSON object only, no markdown: " +
            "{\"key_moments\": [{\"part\": number, \"kind\": \"hook\"|\"reveal\"|\"twist\"|\"fight\"|\"romance\"|\"loss\"|" +
            "\"power-up\"|\"climax\"|\"other\", \"label\": string}]}. List the 5 to 12 moments viewers will remember, exactly as " +
            "the plan has them (do not invent new events), each with its 1-based part and a label of 2 to 6 words.";
        var (json, cost) = await ChatJsonAsync(system, $"Logline: {arc.Logline}\nPLAN\n{plan}\nEnding: {arc.Ending}", ct, models.PlanModel, maxTokens: 1500);
        var moments = ParseMoments(json["key_moments"], arc.Parts.Count);
        if (moments.Count == 0)
        {
            throw new InvalidOperationException("No key moments came back. Try again.");
        }
        return await store.UpdateAsync(id, x =>
        {
            if (x.Arc is null)
            {
                return;
            }
            x.Arc.Moments = moments;
            x.Arc.CostUsd += cost;
            x.SpentUsd += cost;
        }, ct);
    }

    /// <summary>Keeps the current arc in the history before it is replaced, so it can be restored.</summary>
    public static void Snapshot(Project x, string label)
    {
        if (x.Arc is null)
        {
            return;
        }
        var copy = System.Text.Json.JsonSerializer.Deserialize<StoryArc>(
            System.Text.Json.JsonSerializer.Serialize(x.Arc, ProjectStore.Json), ProjectStore.Json)!;
        copy.Label = label;
        copy.SavedAt = DateTimeOffset.UtcNow;
        x.ArcHistory.Insert(0, copy);
        if (x.ArcHistory.Count > 20)
        {
            x.ArcHistory.RemoveRange(20, x.ArcHistory.Count - 20);
        }
    }

    /// <summary>The one-line outline, falling back to the summary for arcs planned before outlines existed.</summary>
    public static string OutlineOf(ArcPart x) => string.IsNullOrWhiteSpace(x.Outline) ? x.Summary : x.Outline;

    private static string Shorten(string text, int max) => text.Length <= max ? text : text[..max] + "...";

    private async Task<Project> SaveOutlineAsync(
        string id, JsonNode json, decimal cost, int total, StoryArc? previous, CancellationToken ct, string label, bool keepUnchangedDetail)
    {
        var parts = (json["parts"] as JsonArray ?? []).Select(n => new ArcPart
        {
            Title = Str(n?["title"]) ?? "",
            Pace = Str(n?["pace"]) is "fast" or "slow" or "medium" ? Str(n?["pace"])! : "medium",
            Panels = int.TryParse(n?["panels"]?.ToString(), out var k) ? Math.Max(1, k) : 1,
            Outline = Str(n?["outline"]) ?? "",
        }).ToList();
        if (parts.Count == 0)
        {
            throw new InvalidOperationException("The planning model returned no story parts. Try again.");
        }
        // Locked parts come back exactly as they were: matched by title, or put back at their old position.
        if (previous is not null)
        {
            var lockedParts = previous.Parts.Select((x, i) => (Part: x, Index: i)).Where(x => x.Part.Locked).ToList();
            foreach (var (lockedPart, index) in lockedParts)
            {
                var match = parts.FindIndex(x => x.Title.Equals(lockedPart.Title, StringComparison.OrdinalIgnoreCase));
                if (match >= 0)
                {
                    parts[match] = lockedPart;
                }
                else
                {
                    parts.Insert(Math.Min(index, parts.Count), lockedPart);
                }
            }
        }
        FitPanels(parts, total, keep: p => p.Locked);
        // A revision keeps the detail of any part whose outline line did not change.
        if (previous is not null && keepUnchangedDetail)
        {
            foreach (var part in parts)
            {
                if (!part.Locked && previous.Parts.FirstOrDefault(o => OutlineOf(o) == part.Outline && o.Title == part.Title) is { } same)
                {
                    part.Summary = same.Summary;
                    part.Beats = same.Beats;
                    part.EndsOn = same.EndsOn;
                }
            }
        }
        var arc = new StoryArc
        {
            Logline = Str(json["logline"]) ?? previous?.Logline ?? "",
            Pacing = Str(json["pacing"]) ?? previous?.Pacing ?? "",
            Ending = Str(json["ending"]) ?? previous?.Ending ?? "",
            PlannedForPanels = total,
            CostUsd = (previous?.CostUsd ?? 0) + cost,
            Parts = parts,
            Moments = ParseMoments(json["key_moments"], parts.Count) is { Count: > 0 } found ? found : previous?.Moments ?? [],
        };
        var changes = (json["character_changes"] as JsonArray ?? [])
            .Select(n => (Name: Str(n?["character"]) ?? "", Stage: new CharacterStage
            {
                FromPart = int.TryParse(n?["from_part"]?.ToString(), out var f) ? Math.Clamp(f, 1, parts.Count) : 2,
                Label = Str(n?["label"]) ?? "New look",
                Changes = Str(n?["changes"]) ?? "",
            }))
            .Where(x => x.Name.Length > 0 && x.Stage.Changes.Length > 0)
            .ToList();
        return await store.UpdateAsync(id, x =>
        {
            Snapshot(x, label);
            x.Arc = arc;
            foreach (var c in x.Characters)
            {
                var mine = changes
                    .Where(ch => ch.Name.Contains(c.Name, StringComparison.OrdinalIgnoreCase) ||
                                 c.Name.Contains(ch.Name, StringComparison.OrdinalIgnoreCase))
                    .Select(ch => ch.Stage)
                    .OrderBy(st => st.FromPart)
                    .ToList();
                // Keep a stage's picture if the new plan describes the same change.
                foreach (var st in mine)
                {
                    st.PortraitFile = c.Stages.FirstOrDefault(o => o.Changes == st.Changes)?.PortraitFile;
                }
                c.Stages = mine;
            }
            x.SpentUsd += cost;
        }, ct);
    }

    /// <summary>Scales the parts' panel counts so they add up to the total, keeping their proportions.</summary>
    public static void FitPanels(List<ArcPart> parts, int total, Func<ArcPart, bool>? keep = null)
    {
        if (keep is not null && parts.Any(keep))
        {
            // Fixed parts keep their size; the others share what's left.
            var free = parts.Where(x => !keep(x)).ToList();
            if (free.Count > 0)
            {
                FitPanels(free, Math.Max(free.Count, total - parts.Where(keep).Sum(x => x.Panels)));
            }
            return;
        }
        var sum = parts.Sum(x => Math.Max(1, x.Panels));
        if (sum == total || parts.Count == 0)
        {
            return;
        }
        var left = total;
        for (var i = 0; i < parts.Count; i++)
        {
            var share = i == parts.Count - 1
                ? left
                : Math.Max(1, (int)Math.Round(Math.Max(1, parts[i].Panels) * (double)total / sum));
            share = Math.Min(share, left - (parts.Count - 1 - i));
            parts[i].Panels = Math.Max(1, share);
            left -= parts[i].Panels;
        }
    }

    // ---------- Episode ----------

    public bool IsRunning(string id) => _episodes.TryGetValue(id, out var t) && !t.IsCompleted;

    /// <summary>
    /// Starts an episode in the background. Unless <paramref name="newStory"/> is set, a story already written for the same
    /// mode (test or full) is reused, with any narration and panels already made, so switching between video and
    /// voice only never rewrites the story or pays twice.
    /// </summary>
    public async Task<Project> StartEpisodeAsync(string id, string mode, bool audioOnly = false, bool newStory = false, int part = 0, CancellationToken ct = default)
    {
        if (QueueRunning(id))
        {
            throw new InvalidOperationException("All parts are being made in a queue. Stop the queue first.");
        }
        return await StartEpisodeCoreAsync(id, mode, audioOnly, newStory, part, ct);
    }

    private async Task<Project> StartEpisodeCoreAsync(string id, string mode, bool audioOnly, bool newStory, int part, CancellationToken ct)
    {
        if (IsRunning(id))
        {
            throw new InvalidOperationException("An episode is already being made for this story.");
        }
        var p = await Load(id, ct);
        RequirePremise(p);
        if (p.Style is null && !audioOnly)
        {
            throw new InvalidOperationException("Choose an art style first.");
        }
        int panelCount;
        if (part > 0)
        {
            var arc = p.Arc ?? throw new InvalidOperationException("Plan the story arc first.");
            if (part > arc.Parts.Count)
            {
                throw new ArgumentException("No such part.");
            }
            mode = "part";
            panelCount = arc.Parts[part - 1].Panels;
        }
        else
        {
            mode = mode == "full" ? "full" : "test";
            panelCount = mode == "full" ? p.FullPanelCount : TestPanels;
        }
        var voice = settings.Load().Voice;
        var previous = GetEpisode(p, part);
        var reuse = !newStory && previous is { Panels.Count: > 0 } && previous.Mode == mode;
        var updated = await store.UpdateAsync(id, x => SetEpisode(x, part, reuse
            ? new Episode
            {
                Mode = mode,
                Part = part,
                AudioOnly = audioOnly,
                Voice = voice,
                Title = previous!.Title,
                Status = "queued",
                Progress = "Using the story already written",
                PanelCount = previous.Panels.Count,
                Panels = previous.Panels.Select(q =>
                {
                    // Narration recorded in another voice is recorded again.
                    if (previous.Voice != voice)
                    {
                        q.AudioFile = null;
                    }
                    return q;
                }).ToList(),
            }
            : new Episode
            {
                Mode = mode,
                Part = part,
                AudioOnly = audioOnly,
                Voice = voice,
                Status = "story",
                Progress = "Writing the story",
                PanelCount = panelCount,
            }), ct);
        _episodes[id] = Task.Run(() => RunEpisodeAsync(id, panelCount, audioOnly, reuse, part));
        return updated;
    }

    private async Task RecordNarrationAsync(string id, int part, List<EpisodePanel> panels)
    {
        var voiceSettings = settings.Load();
        var project = await Load(id, default);
        for (var i = 0; i < panels.Count; i++)
        {
            if (panels[i].AudioFile is { } done && File.Exists(store.FilePath(id, done)))
            {
                continue; // already recorded for this story in this voice
            }
            var file = $"{Prefix(part)}-voice-{i + 1:000}-{Stamp()}.mp3";
            var spent = await SpeakAsync(id, project, panels[i], voiceSettings, file, default);
            panels[i].AudioFile = file; // the video step reads the names from this list
            var n = i + 1;
            await Update(id, part, e =>
            {
                e.Panels[n - 1].AudioFile = file;
                e.Progress = $"Recording narration {n}/{panels.Count}";
            }, spent);
        }
    }

    private async Task RunEpisodeAsync(string id, int panelCount, bool audioOnly, bool reuse, int part)
    {
        try
        {
            var p = await Load(id, default);
            var style = p.Style;

            // 1. Story
            var system = StorySystem(p, panelCount);
            var user = StoryUser(p);
            List<EpisodePanel> panels;
            decimal storyCost;
            string? title;
            if (reuse && GetEpisode(p, part) is { Panels.Count: > 0 } existing)
            {
                panels = existing.Panels;
                storyCost = 0;
                title = existing.Title;
            }
            else if (p.Arc is { Parts.Count: > 0 } arc)
            {
                (panels, storyCost) = await WriteFromArcAsync(id, part, p, arc, system, user, panelCount);
                title = p.Title;
            }
            else
            {
                var (json, cost) = await ChatJsonAsync(system, user, default, maxTokens: Math.Min(32000, 4000 + panelCount * 200));
                panels = ParsePanels(json);
                storyCost = cost;
                title = Str(json["title"]);
            }
            if (panels.Count == 0)
            {
                throw new InvalidOperationException("The story model returned no panels.");
            }
            await Update(id, part, e =>
            {
                e.Title = title ?? p.Title;
                e.Panels = panels;
                e.PanelCount = panels.Count;
                e.Status = audioOnly ? "voice" : "images";
                e.Progress = audioOnly ? $"Recording narration 0/{panels.Count}" : $"Drawing panels 0/{panels.Count}";
            }, storyCost);
            
            if (audioOnly)
            {
                await RecordNarrationAsync(id, part, panels);
                await Update(id, part, e => { e.Status = "video"; e.Progress = "Joining the narration"; }, 0);
                var dir = Directory.CreateDirectory(Path.Combine(store.Folder(id), "work")).FullName;
                var parts = new List<string>();
                for (var i = 0; i < panels.Count; i++)
                {
                    var voice = store.FilePath(id, panels[i].AudioFile ?? $"{Prefix(part)}-voice-{i + 1:000}.mp3");
                    var wav = Path.Combine(dir, $"audio{i + 1:000}.wav");
                    panels[i].Seconds = await ffmpeg.GetDurationSecondsAsync(voice) + 0.4;
                    await ffmpeg.PadAudioAsync(voice, panels[i].Seconds!.Value, wav);
                    parts.Add(wav);
                }
                var joined = Path.Combine(dir, "narration.wav");
                await ffmpeg.ConcatAsync(parts, joined);
                var mp3 = $"{OutputName(part)}-{Stamp()}.mp3";
                await ffmpeg.EncodeMp3Async(joined, store.FilePath(id, mp3));
                var secs = await ffmpeg.GetDurationSecondsAsync(store.FilePath(id, mp3));
                await Update(id, part, e =>
                {
                    e.AudioFile = mp3;
                    e.VideoSeconds = secs;
                    CopySeconds(panels, e);
                    e.Edited = false;
                    e.Status = "done";
                    e.Progress = "Done";
                    e.FinishedAt = DateTimeOffset.UtcNow;
                }, 0);
                return;
            }
            if (style is null)
            {
                throw new InvalidOperationException("Choose an art style first.");
            }

            // 2. Panels: up to 3 at a time. Style sample + portraits of the characters in the panel as references.
            var refCache = new ConcurrentDictionary<string, string>();
            var drawn = 0;
            using var gate = new SemaphoreSlim(3);
            await Task.WhenAll(panels.Select(async (panel, i) =>
            {
                await gate.WaitAsync();
                try
                {
                    if (panel.ImageFile is { } already && File.Exists(store.FilePath(id, already)))
                    {
                        Interlocked.Increment(ref drawn); // drawn in an earlier run of this story
                        return;
                    }
                    var file = $"{Prefix(part)}-panel-{i + 1:000}-{Stamp()}.png";
                    var cost = await DrawPanelAsync(id, p, style, panel, file, refCache);
                    panel.ImageFile = file; // the video step reads the names from this list
                    var done = Interlocked.Increment(ref drawn);
                    await Update(id, part, e =>
                    {
                        e.Panels[i].ImageFile = file;
                        e.Progress = $"Drawing panels {done}/{panels.Count}";
                    }, cost);
                }
                finally
                {
                    gate.Release();
                }
            }));

            // 3. Narration, one line per panel, in the voice chosen on the Voices page.
            await Update(id, part, e => { e.Status = "voice"; e.Progress = $"Recording narration 0/{panels.Count}"; }, 0);
            await RecordNarrationAsync(id, part, panels);

            // 4. Video
            await Update(id, part, e => { e.Status = "video"; e.Progress = "Rendering the 1080p video"; }, 0);
            var work = Directory.CreateDirectory(Path.Combine(store.Folder(id), "work")).FullName;
            var clips = new List<string>();
            var waves = new List<string>();
            for (var i = 0; i < panels.Count; i++)
            {
                var voiceFile = store.FilePath(id, panels[i].AudioFile ?? $"{Prefix(part)}-voice-{i + 1:000}.mp3");
                var seconds = await ffmpeg.GetDurationSecondsAsync(voiceFile) + 0.4;
                panels[i].Seconds = seconds;
                var clip = Path.Combine(work, $"clip{i + 1:000}.mp4");
                var wav = Path.Combine(work, $"audio{i + 1:000}.wav");
                await ffmpeg.StillToClipAsync(store.FilePath(id, panels[i].ImageFile ?? $"{Prefix(part)}-panel-{i + 1:000}.png"), seconds, clip);
                await ffmpeg.PadAudioAsync(voiceFile, seconds, wav);
                clips.Add(clip);
                waves.Add(wav);
                var n = i + 1;
                await Update(id, part, e => e.Progress = $"Rendering the 1080p video {n}/{panels.Count}", 0);
            }
            var video = Path.Combine(work, "video.mp4");
            var audio = Path.Combine(work, "narration.wav");
            await ffmpeg.ConcatAsync(clips, video);
            await ffmpeg.ConcatAsync(waves, audio);
            if (p.BurnCaptions)
            {
                await Update(id, part, e => e.Progress = "Adding captions to the video", 0);
                var srt = Path.Combine(work, "captions.srt");
                await File.WriteAllTextAsync(srt, Captions.ToSrt(CuesFor(panels)));
                var captioned = Path.Combine(work, "video-captions.mp4");
                await ffmpeg.BurnCaptionsAsync(video, srt, captioned, work);
                video = captioned;
            }
            var output = $"{OutputName(part)}-{Stamp()}.mp4";
            await ffmpeg.MuxAsync(video, audio, store.FilePath(id, output));
            var length = await ffmpeg.GetDurationSecondsAsync(store.FilePath(id, output));

            await Update(id, part, e =>
            {
                e.VideoFile = output;
                e.VideoSeconds = length;
                e.CaptionsBurned = p.BurnCaptions;
                CopySeconds(panels, e);
                e.Edited = false;
                e.Status = "done";
                e.Progress = "Done";
                e.FinishedAt = DateTimeOffset.UtcNow;
            }, 0);
        }
        catch (Exception ex)
        {
            await Update(id, part, e =>
            {
                e.Status = "failed";
                e.Error = ex.Message;
                e.RateLimited = ex is OpenRouterException { Status: 429 };
                e.FinishedAt = DateTimeOffset.UtcNow;
            }, 0);
        }
    }

    /// <summary>
    /// Draws one panel: the style sample, then each character's portrait (or their look for this part of the story), then
    /// outfit sheets while there is room (max 10 references).
    /// </summary>
    private async Task<decimal> DrawPanelAsync(
        string id, Project p, StyleOption style, EpisodePanel panel, string file, ConcurrentDictionary<string, string> refCache)
    {
        async Task<string> Ref(string name)
        {
            if (!refCache.TryGetValue(name, out var url))
            {
                url = await DataUrl(id, name, default);
                refCache[name] = url;
            }
            return url;
        }
        var inPanel = p.Characters
            .Where(c => panel.Characters.Any(n => n.Contains(c.Name, StringComparison.OrdinalIgnoreCase) ||
                                                  c.Name.Contains(n, StringComparison.OrdinalIgnoreCase)))
            .Take(4)
            .ToList();
        var refs = new List<string>();
        if (style.SampleFile is { } sample)
        {
            refs.Add(await Ref(sample));
        }
        foreach (var c in inPanel)
        {
            if (c.StageAt(panel.Part) is { PortraitFile: { } stageFile })
            {
                refs.Add(await Ref(stageFile));
            }
            else if (c.PortraitFile is { } portrait)
            {
                refs.Add(await Ref(portrait));
            }
        }
        // Then each character's checked turnaround (the starting look only), then outfit sheets, while there is room.
        foreach (var c in inPanel.Where(c => c.TurnaroundFile is not null && c.StageAt(panel.Part) is null))
        {
            if (refs.Count < 10)
            {
                refs.Add(await Ref(c.TurnaroundFile!));
            }
        }
        foreach (var c in inPanel.Where(c => c.OutfitSheetFile is not null))
        {
            if (refs.Count < 10)
            {
                refs.Add(await Ref(c.OutfitSheetFile!));
            }
        }
        string OutfitFor(Character c) =>
            (panel.Outfits.FirstOrDefault(kv => kv.Key.Contains(c.Name, StringComparison.OrdinalIgnoreCase) ||
                                                c.Name.Contains(kv.Key, StringComparison.OrdinalIgnoreCase)).Value is { } name
                ? c.FindOutfit(name)?.Description
                : null) ?? c.Outfit;
        var who = inPanel.Count == 0
            ? ""
            : " Characters, in the same order as their reference portraits: " + string.Join("; ", inPanel.Select((c, k) =>
                $"character {k + 1} is {c.Look(OutfitFor(c))}" + (c.StageAt(panel.Part) is { } st ? $", now changed: {st.Changes}" : ""))) +
              ". Each character must match their reference portrait (face, hair, body); clothing as described." +
              (inPanel.Any(c => c.TurnaroundFile is not null && c.StageAt(panel.Part) is null)
                  ? " Turnaround sheets after the portraits show the same characters from the front, side and back; keep one-sided details on the correct side."
                  : "");
        var scene = WithoutNames(panel.ImagePrompt, p.Characters, inPanel);
        var prompt = $"{style.Prompt}. {panel.Shot} shot. {scene}.{who} {Prompts.ReferenceUse}{Prompts.Guard(p.Content, inPanel.Any(c => c.Age < 18))}";
        var quality = inPanel.Count >= 2 ? "high" : "low";
        var img = await WithRetry(() => DrawSafeAsync(p, prompt, "16:9", "1K", quality, refs));
        await File.WriteAllBytesAsync(store.FilePath(id, file), img.Bytes);
        return img.CostUsd;
    }

    // ---------- Fixing one panel ----------

    private async Task<(Project P, Episode E, EpisodePanel Panel)> PanelFor(string id, int part, int index, CancellationToken ct)
    {
        if (IsRunning(id))
        {
            throw new InvalidOperationException("Wait for the episode that's being made to finish first.");
        }
        var p = await Load(id, ct);
        var e = GetEpisode(p, part) ?? throw new InvalidOperationException("Make the episode first.");
        if (index < 0 || index >= e.Panels.Count)
        {
            throw new ArgumentException("No such panel.");
        }
        return (p, e, e.Panels[index]);
    }

    /// <summary>Saves edited narration or picture description. Changed narration is recorded again on the next build.</summary>
    public async Task<Project> EditPanelAsync(string id, int part, int index, string? narration, string? imagePrompt, CancellationToken ct = default)
    {
        await PanelFor(id, part, index, ct);
        return await store.UpdateAsync(id, x =>
        {
            var panel = GetEpisode(x, part)!.Panels[index];
            if (narration is not null && narration.Trim() != panel.Narration)
            {
                panel.Narration = narration.Trim();
                panel.AudioFile = null;
                GetEpisode(x, part)!.Edited = true;
            }
            if (imagePrompt is not null)
            {
                panel.ImagePrompt = imagePrompt.Trim();
            }
        }, ct);
    }

    /// <summary>Draws one panel again (with a new description if given), keeping the rest of the episode.</summary>
    public async Task<Project> RedrawPanelAsync(string id, int part, int index, string? imagePrompt, CancellationToken ct = default)
    {
        var (p, _, panel) = await PanelFor(id, part, index, ct);
        var style = p.Style ?? throw new InvalidOperationException("Choose an art style first.");
        if (!string.IsNullOrWhiteSpace(imagePrompt))
        {
            panel.ImagePrompt = imagePrompt.Trim();
        }
        var file = $"{Prefix(part)}-panel-{index + 1:000}-{Stamp()}.png";
        var cost = await DrawPanelAsync(id, p, style, panel, file, new ConcurrentDictionary<string, string>());
        return await store.UpdateAsync(id, x =>
        {
            var ep = GetEpisode(x, part)!;
            ep.Panels[index].ImagePrompt = panel.ImagePrompt;
            ep.Panels[index].ImageFile = file;
            ep.Edited = true;
            ep.CostUsd += cost;
            x.SpentUsd += cost;
        }, ct);
    }

    /// <summary>Records one panel's narration again, in the voice chosen now.</summary>
    public async Task<Project> RevoicePanelAsync(string id, int part, int index, CancellationToken ct = default)
    {
        var (p, _, panel) = await PanelFor(id, part, index, ct);
        var voiceSettings = settings.Load();
        var file = $"{Prefix(part)}-voice-{index + 1:000}-{Stamp()}.mp3";
        var spent = await SpeakAsync(id, p, panel, voiceSettings, file, ct);
        return await store.UpdateAsync(id, x =>
        {
            var ep = GetEpisode(x, part)!;
            ep.Panels[index].AudioFile = file;
            ep.Edited = true;
            ep.CostUsd += spent;
            x.SpentUsd += spent;
        }, ct);
    }

    /// <summary>
    /// Records one panel into <paramref name="file"/>: in the narrator's voice, or, with character voices on, the
    /// narrator's stretches and each voiced character's quoted lines recorded separately and joined. Returns the cost.
    /// </summary>
    private async Task<decimal> SpeakAsync(string id, Project p, EpisodePanel panel, AppSettings voiceSettings, string file, CancellationToken ct)
    {
        var segments = CharacterVoices.Split(p, panel);
        if (segments.Count == 1 && segments[0].Voice is null)
        {
            var one = await WithRateLimitWait(() =>
                client.SpeechAsync(voiceSettings.VoiceModel, Pronouncer.Apply(p.Pronunciations, panel.Narration), voiceSettings.Voice, ct));
            await File.WriteAllBytesAsync(store.FilePath(id, file), one.Bytes, ct);
            return one.CostUsd ?? 0;
        }
        var work = Directory.CreateDirectory(Path.Combine(store.Folder(id), "work", "voices")).FullName;
        var clips = new List<string>();
        decimal cost = 0;
        try
        {
            for (var k = 0; k < segments.Count; k++)
            {
                var s = segments[k];
                var speech = await WithRateLimitWait(() =>
                    client.SpeechAsync(voiceSettings.VoiceModel, Pronouncer.Apply(p.Pronunciations, s.Text), s.Voice ?? voiceSettings.Voice, ct));
                var clip = Path.Combine(work, $"{Path.GetFileNameWithoutExtension(file)}-{k:00}.mp3");
                await File.WriteAllBytesAsync(clip, speech.Bytes, ct);
                clips.Add(clip);
                cost += speech.CostUsd ?? 0;
            }
            await ffmpeg.JoinClipsToMp3Async(clips, store.FilePath(id, file), work);
        }
        finally
        {
            clips.ForEach(c => { try { File.Delete(c); } catch (IOException) { } });
        }
        return cost;
    }

    // ---------- Final video ----------

    /// <summary>Joins every finished part, in order, into one video (or MP3) with a YouTube chapter per part.</summary>
    public async Task<Project> StartFinalAsync(string id, bool audioOnly, CancellationToken ct = default)
    {
        if (IsRunning(id))
        {
            throw new InvalidOperationException("Something is already being made for this story. Wait for it to finish.");
        }
        var p = await Load(id, ct);
        var arc = p.Arc ?? throw new InvalidOperationException("Plan the story arc and make its parts first.");
        var ready = Enumerable.Range(1, arc.Parts.Count)
            .Where(n => p.PartEpisodes.TryGetValue(n, out var e) && e.Status == "done" &&
                        (audioOnly ? e.AudioFile ?? e.VideoFile : e.VideoFile) is not null)
            .ToList();
        if (ready.Count == 0)
        {
            throw new InvalidOperationException(audioOnly
                ? "No parts are finished yet. Make the parts on the Plan tab first."
                : "No parts are finished as video yet. Make the parts (as video) on the Plan tab first.");
        }
        var updated = await store.UpdateAsync(id, x =>
        {
            x.Final ??= new FinalCut();
            x.Final.Status = "building";
            x.Final.Progress = "Starting";
            x.Final.Error = null;
            x.Final.AudioOnly = audioOnly;
            x.Final.Parts = ready;
            x.Final.StartedAt = DateTimeOffset.UtcNow;
            x.Final.FinishedAt = null;
        }, ct);
        _episodes[id] = Task.Run(() => BuildFinalAsync(id, audioOnly, ready));
        return updated;
    }

    private async Task BuildFinalAsync(string id, bool audioOnly, List<int> parts)
    {
        Task Set(Action<FinalCut> change) => store.UpdateAsync(id, x => { if (x.Final is { } f) { change(f); } });
        try
        {
            var p = await Load(id, default);
            var work = Directory.CreateDirectory(Path.Combine(store.Folder(id), "work-final")).FullName;
            var inputs = new List<string>();
            var chapters = new List<Chapter>();
            var at = 0.0;
            foreach (var n in parts)
            {
                var e = p.PartEpisodes[n];
                var source = store.FilePath(id, audioOnly ? (e.AudioFile ?? e.VideoFile)! : e.VideoFile!);
                await Set(f => f.Progress = $"Adding part {n} of {parts.Count}");
                var title = p.Arc is { } arc && n <= arc.Parts.Count ? arc.Parts[n - 1].Title : $"Part {n}";
                chapters.Add(new Chapter { Seconds = at, Title = title });
                if (audioOnly)
                {
                    var wav = Path.Combine(work, $"part{n:00}.wav");
                    await ffmpeg.ToWavAsync(source, wav);
                    inputs.Add(wav);
                    at += await ffmpeg.GetDurationSecondsAsync(wav);
                }
                else
                {
                    inputs.Add(source);
                    at += await ffmpeg.GetDurationSecondsAsync(source);
                }
            }
            await Set(f => f.Progress = audioOnly ? "Joining the narration" : "Joining the parts into one video");
            string output;
            if (audioOnly)
            {
                var joined = Path.Combine(work, "final.wav");
                await ffmpeg.ConcatAsync(inputs, joined);
                output = $"final-{Stamp()}.mp3";
                await ffmpeg.EncodeMp3Async(joined, store.FilePath(id, output));
            }
            else
            {
                // Every part is rendered with the same settings, so they join without re-encoding.
                output = $"final-{Stamp()}.mp4";
                await ffmpeg.ConcatAsync(inputs, store.FilePath(id, output));
            }
            var seconds = await ffmpeg.GetDurationSecondsAsync(store.FilePath(id, output));
            await Set(f =>
            {
                if (audioOnly)
                {
                    f.AudioFile = output;
                }
                else
                {
                    f.VideoFile = output;
                }
                f.Seconds = seconds;
                f.Chapters = chapters;
                f.Status = "done";
                f.Progress = "Done";
                f.FinishedAt = DateTimeOffset.UtcNow;
            });
        }
        catch (Exception ex)
        {
            await Set(f =>
            {
                f.Status = "failed";
                f.Error = ex.Message;
                f.FinishedAt = DateTimeOffset.UtcNow;
            });
        }
    }

    /// <summary>"0:00 Title" lines for the description. YouTube needs the first at 0:00, 3 or more, each 10 s or longer.</summary>
    public static string ChapterText(IEnumerable<Chapter> chapters) =>
        string.Join("\n", chapters.Select(c =>
        {
            var t = TimeSpan.FromSeconds(Math.Floor(c.Seconds));
            var stamp = t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}";
            return $"{stamp} {c.Title}";
        }));

    /// <summary>Opus drafts the YouTube title, description, tags and a thumbnail idea. No spoilers of the ending.</summary>
    public async Task<Project> DraftPublishKitAsync(string id, CancellationToken ct = default)
    {
        var p = await Load(id, ct);
        RequirePremise(p);
        var plan = p.Arc is { } arc
            ? $"Logline: {arc.Logline}\nParts: " + string.Join(" | ", arc.Parts.Select((x, i) => $"{i + 1}. {x.Title}: {OutlineOf(x)}"))
            : "";
        var system =
            "You write YouTube packaging for a manhwa recap channel. Reply with one JSON object only, no markdown: " +
            "{\"title\": string, \"description\": string, \"tags\": [string], \"thumbnail_idea\": string, \"thumbnail_text\": string}. " +
            "title: under 70 characters, curiosity-driven, in the usual style of manhwa recap titles, no clickbait lies. " +
            "description: 2 short paragraphs that hook the viewer and set up the premise WITHOUT spoiling the twists or the ending, " +
            "then one line inviting them to subscribe. Do not add chapter times; they are added separately. " +
            "tags: 10 to 15 search tags. thumbnail_idea: one sentence describing a single striking, readable image (one or two " +
            "characters, a strong emotion, high contrast) that teases the story without spoiling it. thumbnail_text: 2 to 4 " +
            "punchy words to print on the thumbnail. " + Prompts.Rules(p.Content);
        var user = $"{StoryBrief(p)}\n{plan}";
        var (json, cost) = await ChatJsonAsync(system, user, ct, models.PlanModel, maxTokens: 2500);
        return await store.UpdateAsync(id, x =>
        {
            x.Final ??= new FinalCut();
            x.Final.YouTubeTitle = Str(json["title"]) ?? x.Final.YouTubeTitle;
            x.Final.Description = Str(json["description"]) ?? x.Final.Description;
            x.Final.Tags = string.Join(", ", (json["tags"] as JsonArray ?? []).Select(Str).OfType<string>());
            x.Final.ThumbnailIdea = Str(json["thumbnail_idea"]) ?? x.Final.ThumbnailIdea;
            x.Final.ThumbnailText = Str(json["thumbnail_text"]) ?? x.Final.ThumbnailText;
            x.Final.CostUsd += cost;
            x.SpentUsd += cost;
        }, ct);
    }

    /// <summary>Draws a 16:9 thumbnail in the story's art style, using the main characters' portraits.</summary>
    public async Task<Project> DrawThumbnailAsync(string id, CancellationToken ct = default)
    {
        var p = await Load(id, ct);
        var style = p.Style ?? throw new InvalidOperationException("Choose an art style first.");
        var f = p.Final;
        var idea = string.IsNullOrWhiteSpace(f?.ThumbnailIdea) ? p.KeyScene : f!.ThumbnailIdea;
        if (string.IsNullOrWhiteSpace(idea))
        {
            throw new InvalidOperationException("Write a thumbnail idea first, or let Opus draft one.");
        }
        // The characters the idea names; otherwise the lead.
        var drawn = p.Characters.Where(c => c.PortraitFile is not null).ToList();
        var named = drawn.Where(c => c.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Any(w => w.Length > 2 && idea.Contains(w, StringComparison.OrdinalIgnoreCase))).Take(3).ToList();
        var cast = named.Count > 0 ? named : drawn.Take(1).ToList();
        var refs = new List<string>();
        if (style.SampleFile is { } sample)
        {
            refs.Add(await DataUrl(id, sample, ct));
        }
        foreach (var c in cast)
        {
            refs.Add(await DataUrl(id, c.PortraitFile!, ct));
        }
        idea = WithoutNames(idea, p.Characters, cast);
        var who = cast.Count == 0 ? "" : " Characters, in the order of their reference portraits: " + string.Join("; ", cast.Select(c => c.Look(null))) +
                  ". Each must match their reference portrait.";
        var text = string.IsNullOrWhiteSpace(f?.ThumbnailText)
            ? " No text or lettering."
            : $" Large, bold, clean title lettering reading exactly \"{f!.ThumbnailText.Trim()}\", easy to read at small size; no other text.";
        var prompt = $"{style.Prompt}. YouTube thumbnail: one dramatic, high-contrast image with a clear focal point, vivid " +
                     $"colour and strong emotion, readable at small size. {idea}.{who}{text} {Prompts.ReferenceUse}" +
                     Prompts.Guard(p.Content, cast.Any(c => c.Age < 18));
        var img = await WithRetry(() => DrawSafeAsync(p, prompt, "16:9", "2K", "high", refs));
        var file = $"thumbnail-{Stamp()}.png";
        await File.WriteAllBytesAsync(store.FilePath(id, file), img.Bytes, ct);
        return await store.UpdateAsync(id, x =>
        {
            x.Final ??= new FinalCut();
            x.Final.ThumbnailFile = file;
            x.Final.CostUsd += img.CostUsd;
            x.SpentUsd += img.CostUsd;
        }, ct);
    }

    // ---------- Character check ----------

    /// <summary>Characters in a panel who have a reference picture for this part of the story.</summary>
    private static List<(Character C, string Ref)> ReferencesFor(Project p, EpisodePanel panel) =>
        p.Characters
            .Where(c => panel.Characters.Any(n => n.Contains(c.Name, StringComparison.OrdinalIgnoreCase) ||
                                                  c.Name.Contains(n, StringComparison.OrdinalIgnoreCase)))
            .Select(c => (C: c, Ref: c.StageAt(panel.Part)?.PortraitFile ?? c.PortraitFile))
            .Where(x => x.Ref is not null)
            .Take(3)
            .Select(x => (x.C, x.Ref!))
            .ToList();

    /// <summary>
    /// Asks a cheap vision model whether each character in the panel matches their reference portrait, and whether the
    /// drawing has obvious errors. Returns the verdict and the cost.
    /// </summary>
    private async Task<(PanelCheck Check, decimal Cost)> CheckOnePanelAsync(string id, Project p, EpisodePanel panel, ConcurrentDictionary<string, string> refCache)
    {
        async Task<string> Ref(string name) => refCache.TryGetValue(name, out var url) ? url : refCache[name] = await DataUrl(id, name, default);
        var refs = ReferencesFor(p, panel);
        var images = new List<string> { await Ref(panel.ImageFile!) };
        foreach (var (_, r) in refs)
        {
            images.Add(await Ref(r));
        }
        var who = string.Join("\n", refs.Select((x, k) =>
            $"Image {k + 2}: reference portrait of {x.C.Name}: {x.C.Describe(null)}" +
            (x.C.StageAt(panel.Part) is { } st ? $", now changed: {st.Changes}" : "")));
        var system =
            "You check manhwa panels for character consistency. Image 1 is a story panel. The other images are reference " +
            "portraits. For each referenced character, decide whether they appear in the panel and, if so, whether they are " +
            "clearly the same person as their reference: face shape, hair colour and style, eye colour, skin tone, build, age " +
            "and distinctive features. Ignore pose, camera angle, expression, lighting, art detail, and clothing (outfits " +
            "change). Also flag obvious drawing errors: extra or missing limbs or fingers, a broken or melted face, a second " +
            "copy of the same character, or text or watermarks in the image. Be strict about identity, lenient about style. " +
            "Reply with one JSON object only, no markdown: {\"characters\": [{\"name\": string, \"visible\": boolean, " +
            "\"matches\": boolean, \"problem\": string}], \"drawing_ok\": boolean, \"drawing_problem\": string, " +
            "\"score\": number}. problem: empty if fine, otherwise a short instruction-style fix, e.g. \"hair should be black " +
            "and short, not brown\". score: 1 to 10 for overall consistency.";
        var user = $"Panel description: {panel.ImagePrompt}\nCharacters meant to be in it: {string.Join(", ", panel.Characters)}\n{who}";
        var result = await WithRetry(() => client.ChatWithImagesAsync(models.VisionModel, system, user, images,
            new JsonObject { ["max_tokens"] = 800 }));
        var text = result.Content;
        var start = text.IndexOf('{');
        var end = text.LastIndexOf('}');
        var json = start >= 0 && end > start ? JsonNode.Parse(text[start..(end + 1)]) : null;
        var problems = new List<string>();
        foreach (var n in json?["characters"] as JsonArray ?? [])
        {
            var name = Str(n?["name"]) ?? "A character";
            var visible = Bool(n?["visible"]) ?? true;
            var matches = Bool(n?["matches"]) ?? true;
            if (visible && !matches)
            {
                var problem = Str(n?["problem"]) is { Length: > 0 } pr ? pr : "doesn't match the reference";
                problems.Add($"{name}: {problem}");
            }
        }
        if (Bool(json?["drawing_ok"]) == false)
        {
            problems.Add(Str(json?["drawing_problem"]) is { Length: > 0 } dp ? dp : "drawing error");
        }
        var check = new PanelCheck
        {
            Verdict = problems.Count > 0 ? "flagged" : "ok",
            Problem = string.Join("; ", problems),
            Score = Int(json?["score"]) ?? 0,
            ImageFile = panel.ImageFile,
        };
        return (check, result.CostUsd);
    }

    private Task SetCheck(string id, int slot, Action<Episode> change, decimal cost = 0) => Update(id, slot, change, cost);

    /// <summary>Checks every drawn panel with characters (skipping ones already checked for the same picture).</summary>
    public async Task<Project> StartCheckAsync(string id, int slot, bool recheckAll, CancellationToken ct = default)
    {
        if (IsRunning(id) || QueueRunning(id))
        {
            throw new InvalidOperationException("Wait for what's being made to finish first.");
        }
        var p = await Load(id, ct);
        var e = GetEpisode(p, slot) ?? throw new InvalidOperationException("Make the episode first.");
        if (e.AudioOnly)
        {
            throw new InvalidOperationException("A voice-only episode has no pictures to check.");
        }
        var updated = await store.UpdateAsync(id, x =>
        {
            var ep = GetEpisode(x, slot)!;
            ep.CheckStatus = "checking";
            ep.CheckProgress = "Starting";
        }, ct);
        _episodes[id] = Task.Run(() => RunCheckAsync(id, slot, recheckAll, redraw: false));
        return updated;
    }

    /// <summary>Redraws every flagged panel with the problem as a fix instruction, then checks it again.</summary>
    public async Task<Project> StartRedrawFlaggedAsync(string id, int slot, CancellationToken ct = default)
    {
        if (IsRunning(id) || QueueRunning(id))
        {
            throw new InvalidOperationException("Wait for what's being made to finish first.");
        }
        var p = await Load(id, ct);
        var e = GetEpisode(p, slot) ?? throw new InvalidOperationException("Make the episode first.");
        if (!e.Panels.Any(q => q.Check is { Verdict: "flagged" } c && c.ImageFile == q.ImageFile))
        {
            throw new InvalidOperationException("No flagged panels to redraw.");
        }
        var updated = await store.UpdateAsync(id, x =>
        {
            var ep = GetEpisode(x, slot)!;
            ep.CheckStatus = "redrawing";
            ep.CheckProgress = "Starting";
        }, ct);
        _episodes[id] = Task.Run(() => RunCheckAsync(id, slot, recheckAll: false, redraw: true));
        return updated;
    }

    /// <summary>The creator looked at a flagged panel and is happy with it.</summary>
    public Task<Project> AcceptPanelAsync(string id, int slot, int index, CancellationToken ct = default) =>
        store.UpdateAsync(id, x =>
        {
            if (GetEpisode(x, slot) is { } e && index >= 0 && index < e.Panels.Count && e.Panels[index].Check is { } c)
            {
                c.Verdict = "accepted";
            }
        }, ct);

    private async Task RunCheckAsync(string id, int slot, bool recheckAll, bool redraw)
    {
        try
        {
            var p = await Load(id, default);
            var e = GetEpisode(p, slot)!;
            var refCache = new ConcurrentDictionary<string, string>();
            var targets = e.Panels.Select((q, i) => (q, i))
                .Where(t => t.q.ImageFile is not null && ReferencesFor(p, t.q).Count > 0)
                .Where(t => redraw
                    ? t.q.Check is { Verdict: "flagged" } c && c.ImageFile == t.q.ImageFile
                    : recheckAll || t.q.Check?.ImageFile != t.q.ImageFile)
                .ToList();
            var done = 0;
            var failures = 0;
            string? lastError = null;
            using var gate = new SemaphoreSlim(redraw ? 2 : 4);
            await Task.WhenAll(targets.Select(async t =>
            {
                await gate.WaitAsync();
                try
                {
                    var panel = t.q;
                    decimal cost = 0;
                    if (redraw && p.Style is { } style)
                    {
                        var fix = panel.Check!.Problem;
                        var fixedPanel = new EpisodePanel
                        {
                            Shot = panel.Shot, Characters = panel.Characters, Part = panel.Part, Outfits = panel.Outfits,
                            ImagePrompt = $"{panel.ImagePrompt}. Important corrections: {fix}",
                        };
                        var file = $"{Prefix(slot)}-panel-{t.i + 1:000}-{Stamp()}.png";
                        cost += await DrawPanelAsync(id, p, style, fixedPanel, file, refCache);
                        panel.ImageFile = file;
                    }
                    var (check, c) = await CheckOnePanelAsync(id, p, panel, refCache);
                    cost += c;
                    var n = Interlocked.Increment(ref done);
                    await SetCheck(id, slot, ep =>
                    {
                        if (t.i < ep.Panels.Count)
                        {
                            ep.Panels[t.i].Check = check;
                            if (redraw)
                            {
                                ep.Panels[t.i].ImageFile = panel.ImageFile;
                                ep.Edited = true;
                            }
                        }
                        ep.CheckProgress = redraw ? $"Redrawing flagged panels {n}/{targets.Count}" : $"Checking panels {n}/{targets.Count}";
                    }, cost);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // One bad reply shouldn't stop the rest; report it at the end.
                    Interlocked.Increment(ref done);
                    Interlocked.Increment(ref failures);
                    lastError = ex.Message;
                }
                finally
                {
                    gate.Release();
                }
            }));
            await SetCheck(id, slot, ep =>
            {
                var flagged = ep.Panels.Count(q => q.Check is { Verdict: "flagged" } c && c.ImageFile == q.ImageFile);
                ep.CheckStatus = "done";
                ep.CheckProgress = targets.Count == 0
                    ? "Nothing new to check."
                    : (flagged == 0 ? "Every checked panel looks right." : $"{flagged} panel{(flagged == 1 ? "" : "s")} flagged.") +
                      (failures > 0 ? $" {failures} couldn't be checked: {lastError}" : "");
            });
        }
        catch (Exception ex)
        {
            await SetCheck(id, slot, ep => { ep.CheckStatus = "failed"; ep.CheckProgress = ex.Message; });
        }
    }

    // ---------- Captions ----------

    private static void CopySeconds(List<EpisodePanel> from, Episode to)
    {
        for (var i = 0; i < from.Count && i < to.Panels.Count; i++)
        {
            to.Panels[i].Seconds = from[i].Seconds;
        }
    }

    /// <summary>Caption cues for panels whose on-screen time is known; the text is shown while it's spoken.</summary>
    private static List<Captions.Cue> CuesFor(List<EpisodePanel> panels, double offset = 0)
    {
        var lines = new List<(string, double, double)>();
        var at = offset;
        foreach (var q in panels)
        {
            var seconds = q.Seconds ?? 0;
            lines.Add((q.Narration, at, Math.Max(0.5, seconds - 0.4)));
            at += seconds;
        }
        return Captions.FromLines(lines);
    }

    /// <summary>Fills in on-screen times for episodes built before they were recorded, from the narration files.</summary>
    private async Task<List<EpisodePanel>> TimedPanels(string id, Episode e)
    {
        var panels = e.Panels.Select(q => q).ToList();
        foreach (var q in panels.Where(q => q.Seconds is null))
        {
            if (q.AudioFile is { } a && File.Exists(store.FilePath(id, a)))
            {
                q.Seconds = await ffmpeg.GetDurationSecondsAsync(store.FilePath(id, a)) + 0.4;
            }
        }
        if (panels.Any(q => q.Seconds is null))
        {
            throw new InvalidOperationException("Build the video or MP3 first; captions are timed from the recorded narration.");
        }
        return panels;
    }

    /// <summary>SRT captions for an episode (0 = test/full, otherwise the part).</summary>
    public async Task<string> CaptionsAsync(string id, int slot, CancellationToken ct = default)
    {
        var p = await Load(id, ct);
        var e = GetEpisode(p, slot) ?? throw new InvalidOperationException("Make the episode first.");
        if (e.Status != "done")
        {
            throw new InvalidOperationException("Captions are ready once the episode is finished.");
        }
        return Captions.ToSrt(CuesFor(await TimedPanels(id, e)));
    }

    /// <summary>SRT captions for the final video: each part's captions moved to where its chapter starts.</summary>
    public async Task<string> FinalCaptionsAsync(string id, CancellationToken ct = default)
    {
        var p = await Load(id, ct);
        var f = p.Final;
        if (f is not { Status: "done" } || f.Chapters.Count != f.Parts.Count)
        {
            throw new InvalidOperationException("Build the final video first.");
        }
        var cues = new List<Captions.Cue>();
        for (var k = 0; k < f.Parts.Count; k++)
        {
            if (p.PartEpisodes.TryGetValue(f.Parts[k], out var e))
            {
                cues.AddRange(CuesFor(await TimedPanels(id, e), f.Chapters[k].Seconds));
            }
        }
        return Captions.ToSrt(cues);
    }

    // ---------- Making every part in a queue ----------

    private readonly ConcurrentDictionary<string, CancellationTokenSource> _queues = new();

    public bool QueueRunning(string id) => _queues.ContainsKey(id);

    /// <summary>The parts still to make: not finished, or finished without the file this mode needs.</summary>
    private static List<int> PartsToMake(Project p, bool audioOnly) =>
        Enumerable.Range(1, p.Arc?.Parts.Count ?? 0)
            .Where(n => !(p.PartEpisodes.TryGetValue(n, out var e) && e.Status == "done" &&
                          (audioOnly ? e.AudioFile ?? e.VideoFile : e.VideoFile) is not null))
            .ToList();

    /// <summary>Makes every unfinished part, one after another. Stops for the day at the voice limit and carries on after.</summary>
    public async Task<Project> StartQueueAsync(string id, bool audioOnly, CancellationToken ct = default)
    {
        if (QueueRunning(id) || IsRunning(id))
        {
            throw new InvalidOperationException("Something is already being made for this story. Wait for it to finish, or stop it.");
        }
        var p = await Load(id, ct);
        RequirePremise(p);
        if (p.Arc is not { Parts.Count: > 0 })
        {
            throw new InvalidOperationException("Plan the story arc first.");
        }
        if (!audioOnly && p.Style is null)
        {
            throw new InvalidOperationException("Choose an art style first.");
        }
        var parts = PartsToMake(p, audioOnly);
        if (parts.Count == 0)
        {
            throw new InvalidOperationException("Every part is already made.");
        }
        var updated = await store.UpdateAsync(id, x => x.Queue = new PartQueue
        {
            AudioOnly = audioOnly,
            Parts = parts,
            Current = parts[0],
            Message = $"Making part {parts[0]}",
        }, ct);
        RunQueue(id);
        return updated;
    }

    /// <summary>Carries on a waiting or interrupted queue (also called by the background watcher).</summary>
    public async Task<Project> ResumeQueueAsync(string id, CancellationToken ct = default)
    {
        var p = await Load(id, ct);
        if (p.Queue is not { Status: "waiting" or "running" } || QueueRunning(id))
        {
            return p;
        }
        if (IsRunning(id))
        {
            throw new InvalidOperationException("Something else is being made for this story. Try again when it finishes.");
        }
        var updated = await store.UpdateAsync(id, x =>
        {
            x.Queue!.Status = "running";
            x.Queue.ResumeAt = null;
            x.Queue.Message = "Carrying on";
        }, ct);
        RunQueue(id);
        return updated;
    }

    public async Task<Project> StopQueueAsync(string id, CancellationToken ct = default)
    {
        if (_queues.TryGetValue(id, out var cts))
        {
            await cts.CancelAsync();
        }
        return await store.UpdateAsync(id, x =>
        {
            if (x.Queue is { Status: "running" or "waiting" } q)
            {
                q.Status = "stopped";
                q.ResumeAt = null;
                q.Message = "Stopped. The part being made finishes first; what's made is kept.";
                q.FinishedAt = DateTimeOffset.UtcNow;
            }
        }, ct);
    }

    private void RunQueue(string id)
    {
        var cts = new CancellationTokenSource();
        if (!_queues.TryAdd(id, cts))
        {
            return;
        }
        _ = Task.Run(async () =>
        {
            try
            {
                await RunQueueAsync(id, cts.Token);
            }
            finally
            {
                _queues.TryRemove(id, out _);
            }
        });
    }

    private async Task RunQueueAsync(string id, CancellationToken stop)
    {
        Task Set(Action<PartQueue> change) => store.UpdateAsync(id, x => { if (x.Queue is { } q) { change(q); } });
        try
        {
            while (!stop.IsCancellationRequested)
            {
                var p = await Load(id, default);
                var q = p.Queue!;
                var next = q.Parts.Where(n => !q.Done.Contains(n)).Cast<int?>().FirstOrDefault();
                if (next is not { } part)
                {
                    await Set(x =>
                    {
                        x.Status = "done";
                        x.Message = $"All {x.Parts.Count} parts made.";
                        x.FinishedAt = DateTimeOffset.UtcNow;
                    });
                    return;
                }
                await Set(x => { x.Current = part; x.Message = $"Making part {part} ({x.Done.Count + 1} of {x.Parts.Count})"; });
                // Reuses whatever this part already has (story, pictures, recorded lines), so a resumed part picks up where it stopped.
                await StartEpisodeCoreAsync(id, "test", q.AudioOnly, newStory: false, part, default);
                if (_episodes.TryGetValue(id, out var job))
                {
                    await job;
                }
                var e = GetEpisode(await Load(id, default), part);
                if (e is { Status: "done" })
                {
                    await Set(x => x.Done.Add(part));
                    continue;
                }
                if (e is { RateLimited: true })
                {
                    // Free models have a daily request limit. Rather than guess when it resets, try again every hour;
                    // a refused try costs nothing, and the part picks up from the last line recorded.
                    await Set(x =>
                    {
                        x.Status = "waiting";
                        x.ResumeAt = DateTimeOffset.UtcNow.AddHours(1);
                        x.Message = $"Hit OpenRouter's rate limit during part {part} (the free voice model allows a set number of " +
                                    "recordings a day). Trying again every hour while the app is running.";
                    });
                    return;
                }
                await Set(x =>
                {
                    x.Status = "failed";
                    x.Message = $"Part {part} failed: {e?.Error ?? "unknown error"}. Fix it, then start the queue again; finished parts are kept.";
                    x.FinishedAt = DateTimeOffset.UtcNow;
                });
                return;
            }
        }
        catch (Exception ex)
        {
            await Set(x =>
            {
                x.Status = "failed";
                x.Message = ex.Message;
                x.FinishedAt = DateTimeOffset.UtcNow;
            });
        }
    }

    // ---------- Story bible ----------

    /// <summary>
    /// Reads one written part and records the facts it establishes (replacing that part's earlier facts), using the
    /// story model. Returns the cost. Never throws: a missed bible update must not fail an episode.
    /// </summary>
    private async Task<decimal> CollectFactsAsync(string id, int part, List<EpisodePanel> partPanels)
    {
        if (partPanels.Count == 0)
        {
            return 0;
        }
        try
        {
            var p = await Load(id, default);
            var known = BibleBefore(p, part);
            var system =
                "You keep the story bible for a serialised manhwa. Read the part below and list the lasting facts it establishes " +
                "or changes that later parts must stay consistent with: names and titles, ranks and levels, powers and their " +
                "limits, items owned or lost, injuries, relationships and loyalties, who knows which secret, where characters " +
                "are, deaths, promises and debts. Only facts shown in this text; no guesses about the future. Skip anything " +
                "already in the bible unless it changed. Reply with one JSON object only, no markdown: {\"facts\": [string]}, " +
                "at most 15 facts, each one short sentence naming who or what it is about.";
            var user = $"{known}PART {part} AS WRITTEN\n" + string.Join("\n", partPanels.Select((q, i) => $"{i + 1}. {q.Narration}"));
            var (json, cost) = await ChatJsonAsync(system, user, default, maxTokens: 1500);
            var facts = (json["facts"] as JsonArray ?? []).Select(Str).OfType<string>().Select(f => f.Trim()).Where(f => f.Length > 0).Take(15).ToList();
            await store.UpdateAsync(id, x =>
            {
                x.Bible[part] = facts;
                x.SpentUsd += cost;
            });
            return 0; // already added to the project's spend above
        }
        catch
        {
            return 0;
        }
    }

    /// <summary>Collects the facts again from the part's made episode (or the full episode's panels for that part).</summary>
    public async Task<Project> CollectBibleAsync(string id, int part, CancellationToken ct = default)
    {
        var p = await Load(id, ct);
        var panels = (p.PartEpisodes.TryGetValue(part, out var e) && e.Panels.Count > 0 ? e.Panels : p.Episode?.Panels ?? [])
            .Where(q => q.Part == part).ToList();
        if (panels.Count == 0)
        {
            throw new InvalidOperationException($"Part {part} hasn't been written yet.");
        }
        await CollectFactsAsync(id, part, panels);
        return await Load(id, ct);
    }

    // ---------- Filling a missed beat ----------

    /// <summary>
    /// Writes, draws and voices a few panels for one beat the writer skipped, and slots them in where the beat belongs.
    /// <paramref name="slot"/> is the episode (0 = test/full, otherwise the part episode); <paramref name="arcPart"/> and
    /// <paramref name="beat"/> are 1-based.
    /// </summary>
    public async Task<Project> FillBeatAsync(string id, int slot, int arcPart, int beat, CancellationToken ct = default)
    {
        if (IsRunning(id))
        {
            throw new InvalidOperationException("Wait for the episode that's being made to finish first.");
        }
        var p = await Load(id, ct);
        var e = GetEpisode(p, slot) ?? throw new InvalidOperationException("Make the episode first.");
        var arc = p.Arc ?? throw new InvalidOperationException("This episode has no plan to check against.");
        if (arcPart < 1 || arcPart > arc.Parts.Count)
        {
            throw new ArgumentException("No such part.");
        }
        var x = arc.Parts[arcPart - 1];
        var beats = BeatsOf(x);
        if (beat < 1 || beat > beats.Count)
        {
            throw new ArgumentException("No such beat.");
        }
        if (!e.AudioOnly && p.Style is null)
        {
            throw new InvalidOperationException("Choose an art style first.");
        }

        static int BeatNo(EpisodePanel q) => q.Beat is { } b && int.TryParse(b.Split('.')[0], out var n) ? n : 0;
        var inPart = e.Panels.Select((q, i) => (q, i)).Where(t => t.q.Part == arcPart).ToList();
        var before = inPart.Where(t => BeatNo(t.q) is > 0 and var n && n < beat).Select(t => t.i).DefaultIfEmpty(-1).Max();
        var at = before >= 0 ? before + 1 : inPart.Count > 0 ? inPart[0].i : e.Panels.Count;
        var count = Math.Clamp((int)Math.Round(x.Panels / (double)Math.Max(1, beats.Count)), 2, 4);

        var prev = e.Panels.Take(at).TakeLast(6).Select(q => q.Narration).ToList();
        var next = e.Panels.Skip(at).Take(2).Select(q => q.Narration).ToList();
        var task =
            $"NOW WRITE: exactly {count} new panels for part {arcPart} \"{x.Title}\" ({x.Pace} pace: {PaceGuide(x.Pace)}) that dramatise " +
            $"this beat, which is missing from the story: Beat {beat}: {beats[beat - 1]}\n" +
            "They are inserted between the panels below, so pick up exactly where the BEFORE panels stop and lead naturally into " +
            "the AFTER panels. Do not repeat what BEFORE already shows and do not show what AFTER shows.\n" +
            $"BEFORE: {(prev.Count == 0 ? "(this is the start of the part)" : string.Join(" ", prev))}\n" +
            $"AFTER: {(next.Count == 0 ? "(this is the end of the episode)" : string.Join(" ", next))}\n" +
            $"Set \"beat\" to {beat} for every panel.";
        var system = StorySystem(p, count).Replace(
            $"Write exactly {count} panels that tell a complete, gripping episode with a hook, rising tension and a cliffhanger. ",
            $"Write exactly {count} panels. ");
        var user = $"{StoryUser(p)}\n\nSTORY PLAN SO FAR\n{PlanUpTo(p, arc, arcPart - 1)}\n\n{BibleBefore(p, arcPart)}{task}";
        var (json, cost) = await ChatJsonAsync(system, user, ct, maxTokens: 4000 + count * 250);
        var added = ParsePanels(json).Take(count).ToList();
        if (added.Count == 0)
        {
            throw new InvalidOperationException("The story model returned no panels. Try again.");
        }
        foreach (var q in added)
        {
            q.Part = arcPart;
            q.Beat = $"{beat}. {beats[beat - 1]}";
        }

        // Pictures (unless voice only) and narration, with new file names so nothing already made is overwritten.
        if (!e.AudioOnly)
        {
            var refCache = new ConcurrentDictionary<string, string>();
            for (var k = 0; k < added.Count; k++)
            {
                var file = $"{Prefix(slot)}-panel-fill-{Stamp()}-{k + 1}.png";
                cost += await DrawPanelAsync(id, p, p.Style!, added[k], file, refCache);
                added[k].ImageFile = file;
            }
        }
        var voiceSettings = settings.Load();
        for (var k = 0; k < added.Count; k++)
        {
            var file = $"{Prefix(slot)}-voice-fill-{Stamp()}-{k + 1}.mp3";
            cost += await SpeakAsync(id, p, added[k], voiceSettings, file, ct);
            added[k].AudioFile = file;
        }

        return await store.UpdateAsync(id, y =>
        {
            var ep = GetEpisode(y, slot)!;
            ep.Panels.InsertRange(Math.Min(at, ep.Panels.Count), added);
            ep.PanelCount = ep.Panels.Count;
            ep.Edited = true;
            ep.CostUsd += cost;
            y.SpentUsd += cost;
        }, ct);
    }

    // ---------- Pronunciation ----------

    /// <summary>
    /// The story model proposes how the narrator should say the characters' names and other unusual words, as phonetic
    /// respellings. Adds only words not in the list yet, so the creator's own entries are kept.
    /// </summary>
    public async Task<Project> SuggestPronunciationsAsync(string id, CancellationToken ct = default)
    {
        var p = await Load(id, ct);
        RequirePremise(p);
        var system =
            "You help an English text-to-speech narrator say names correctly. Reply with one JSON object only, no markdown: " +
            "{\"pronunciations\": [{\"word\": string, \"say_as\": string}]}. " +
            "List every character name (and each part of a full name that may appear on its own) plus any made-up, foreign or " +
            "unusual words (places, skills, ranks, items) from the story. word: exactly as written in the story. say_as: a simple " +
            "phonetic respelling an English voice will read correctly, using plain letters and hyphens between syllables, with " +
            "the stressed syllable in capitals only when stress matters (e.g. Hae-in -> Heh-in, Jin-woo -> Jin-woo, Seo -> Suh). " +
            "Leave out ordinary English words and names any English speaker already says correctly. At most 30 entries.";
        var known = p.Pronunciations.Count == 0 ? "none" : string.Join("; ", p.Pronunciations.Select(x => $"{x.Word} = {x.SayAs}"));
        var cast = p.Characters.Count == 0 ? "none" : string.Join("; ", p.Characters.Select(c => $"{c.Name} ({c.Race})"));
        var user = $"Title: {p.Title}\nGenre and themes: {p.Genre}\nPremise: {p.Premise}\nCharacters: {cast}\n" +
                   (p.Arc is { } arc ? $"Story plan: {arc.Logline}\n" : "") +
                   $"Already listed (skip these): {known}";
        var (json, cost) = await ChatJsonAsync(system, user, ct, maxTokens: 1500);

        var suggested = (json["pronunciations"] as JsonArray ?? [])
            .Select(x => new Pronunciation { Word = Str(x?["word"])?.Trim() ?? "", SayAs = Str(x?["say_as"])?.Trim() ?? "" })
            .Where(x => x.Word.Length > 0 && x.SayAs.Length > 0)
            .ToList();
        return await store.UpdateAsync(id, x =>
        {
            x.Pronunciations = Pronouncer.Clean([.. x.Pronunciations, .. suggested]);
            x.SpentUsd += cost;
        }, ct);
    }

    /// <summary>A short spoken sample of a respelling, in the chosen voice, so the creator can hear it before recording.</summary>
    /// <remarks>The text is spoken as typed (it is already the respelling), not run through the list again.</remarks>
    public async Task<SpeechResult> PronunciationSampleAsync(string id, string text, CancellationToken ct = default)
    {
        await Load(id, ct); // the story must exist; its spend is updated below
        text = text.Trim();
        if (text.Length == 0)
        {
            throw new ArgumentException("Type how the word should be said first.");
        }
        if (text.Length > 200)
        {
            throw new ArgumentException("Keep the sample short (up to 200 characters).");
        }
        var voiceSettings = settings.Load();
        var speech = await WithRateLimitWait(() =>
            client.SpeechAsync(voiceSettings.VoiceModel, text, voiceSettings.Voice, ct));
        if (speech.CostUsd is > 0)
        {
            await store.UpdateAsync(id, x => x.SpentUsd += speech.CostUsd.Value, ct);
        }
        return speech;
    }

    // ---------- Helpers ----------

    private Task Update(string id, int part, Action<Episode> change, decimal cost) =>
        store.UpdateAsync(id, p =>
        {
            if (GetEpisode(p, part) is { } e)
            {
                change(e);
                e.CostUsd += cost;
            }
            p.SpentUsd += cost;
        });

    /// <summary>The test/full episode (part 0) or the episode made for one arc part (1-based).</summary>
    public static Episode? GetEpisode(Project p, int part) =>
        part == 0 ? p.Episode : p.PartEpisodes.GetValueOrDefault(part);

    private static void SetEpisode(Project p, int part, Episode e)
    {
        if (part == 0)
        {
            p.Episode = e;
        }
        else
        {
            p.PartEpisodes[part] = e;
        }
    }

    /// <summary>File prefix, so each part's panels and narration don't overwrite the main episode's.</summary>
    private static string Prefix(int part) => part == 0 ? "ep" : $"p{part:00}";

    private static string OutputName(int part) => part == 0 ? "episode" : $"part-{part:00}";

    private static string PaceGuide(string pace) => pace switch
    {
        "fast" => "a lot happens per panel: action, reveals, quick cuts, punchy lines",
        "slow" => "few events per panel: linger on emotion, atmosphere, reactions and build-up",
        _ => "steady progress with room for reactions",
    };

    private static List<EpisodePanel> ParsePanels(JsonNode json) =>
        (json["panels"] as JsonArray ?? []).Select(n => new EpisodePanel
        {
            Shot = Str(n?["shot"]) ?? "medium",
            Characters = (n?["characters"] as JsonArray ?? []).Select(Str).OfType<string>().ToList(),
            ImagePrompt = Str(n?["image_prompt"]) ?? "",
            Narration = Str(n?["narration"]) ?? "",
            Speakers = (n?["speakers"] as JsonArray ?? []).Select(Str).OfType<string>().ToList(),
            Outfits = (n?["outfits"] as JsonObject ?? [])
                .Select(kv => (kv.Key, Value: Str(kv.Value)))
                .Where(kv => kv.Value is not null)
                .ToDictionary(kv => kv.Key, kv => kv.Value!, StringComparer.OrdinalIgnoreCase),
        }).Where(x => x.Narration.Length > 0).ToList();

    private static string StorySystem(Project p, int panelCount) =>
        "You are a manhwa story planner and narrator for a YouTube recap channel. Reply with one JSON object only, no markdown: " +
        "{\"title\": string, \"panels\": [{\"shot\": \"wide\"|\"medium\"|\"close-up\", \"characters\": [string], " +
        "\"outfits\": {character name: outfit name}, \"beat\": number or null, " +
        "\"image_prompt\": string, \"narration\": string}]}. " +
        $"Write exactly {panelCount} panels that tell a complete, gripping episode with a hook, rising tension and a cliffhanger. " +
        "characters: names of the defined characters visible in the panel (max 4, can be empty). " +
        "outfits: for each character in the panel, the name of one of their listed outfits that fits the scene; " +
        "keep outfits consistent within a scene and change them only when the story moves to a new time or place. " +
        "image_prompt: what is visible in the panel (setting, action, expressions, camera), in English, no dialogue, no text. " +
        $"narration: {Math.Max(8, p.WordsPerPanel - 3)} to {p.WordsPerPanel + 3} words of narration in this style: {Prompts.Narration(p.NarrationStyle)} " +
        "in present tense, written to be read aloud." + CharacterVoices.WriterRule(p) + " " + Prompts.NoFutureKnowledge + Prompts.Rules(p.Content);

    private static string StoryUser(Project p)
    {
        var cast = p.Characters.Count == 0
            ? "No predefined characters."
            : string.Join("\n", p.Characters.Select(c =>
                $"- {c.Describe(null)} (role: {c.Role}). Outfits: " +
                string.Join("; ", c.AllOutfits.Select(o => $"\"{o.Name}\" = {o.Description}"))));
        return $"Title: {p.Title}\nGenre and themes: {p.Genre}\nPremise: {p.Premise}\nMain characters:\n{cast}" + p.Previously?.WriterBlock();
    }

    /// <summary>The plan up to and including one part (0-based); later parts, the ending and later looks are withheld.</summary>
    private static string PlanUpTo(Project p, StoryArc arc, int part) =>
        string.Join("\n", arc.Parts.Take(part + 1).Select((x, i) =>
            $"Part {i + 1}: {x.Title} ({x.Panels} panels, {x.Pace} pace). {(x.Summary.Length > 0 ? x.Summary : x.Outline)}" +
            (i < part ? $" (already written; ended on: {x.EndsOn})" : ""))) +
        (part < arc.Parts.Count - 1 ? "\n(Later parts exist but are deliberately not shown. Do not anticipate them.)" : "") +
        string.Concat(p.Characters.SelectMany(c => c.Stages.Where(st => st.FromPart <= part + 1).Select(st =>
            $"\nFrom part {st.FromPart}, {c.Name} looks different ({st.Label}): {st.Changes}")));

    private static List<string> BeatsOf(ArcPart part) =>
        part.Beats.Split('\n').Select(b => b.Trim().TrimStart('-', '*', ' ')).Where(b => b.Length > 0).ToList();

    /// <summary>Facts from parts before this one (1-based), for the writer. Empty when there are none.</summary>
    private static string BibleBefore(Project p, int part)
    {
        var facts = p.Bible.Where(kv => kv.Key < part).OrderBy(kv => kv.Key)
            .SelectMany(kv => kv.Value.Select(f => $"- (part {kv.Key}) {f}")).ToList();
        return facts.Count == 0
            ? ""
            : "STORY BIBLE (facts already established; stay consistent with every one of them, and if a fact changes, show " +
              "why on the page)\n" + string.Join("\n", facts) + "\n\n";
    }

    /// <summary>
    /// Writes the panels part by part from the planned arc, in chunks the story model handles well,
    /// passing the plan and the story so far so the whole thing stays on course.
    /// A test run writes only the opening of part 1.
    /// </summary>
    private async Task<(List<EpisodePanel> Panels, decimal Cost)> WriteFromArcAsync(
        string id, int onlyPart, Project p, StoryArc arc, string baseSystem, string baseUser, int panelCount)
    {
        const int chunk = 20;
        // The writer sees the plan only up to the part being written (PlanUpTo), so nothing from the future leaks in.
        // Each job covers a slice of one part's beats, so every beat is written, in order, with room to breathe.
        var jobs = new List<(int Part, int Count, bool Last, List<string> Beats, int FirstBeat)>();
        if (onlyPart == 0 && panelCount < arc.Parts.Sum(x => x.Panels))
        {
            // Test run: the opening only, i.e. the first beats of part 1 that fit.
            var beats = BeatsOf(arc.Parts[0]);
            var fit = Math.Max(1, (int)Math.Ceiling(beats.Count * panelCount / (double)Math.Max(1, arc.Parts[0].Panels)));
            jobs.Add((0, panelCount, false, beats.Take(Math.Min(beats.Count, Math.Max(1, fit))).ToList(), 0));
        }
        else
        {
            for (var i = 0; i < arc.Parts.Count; i++)
            {
                if (onlyPart > 0 && i != onlyPart - 1)
                {
                    continue;
                }
                var beats = BeatsOf(arc.Parts[i]);
                var chunks = (int)Math.Ceiling(arc.Parts[i].Panels / (double)chunk);
                var done = 0;
                for (int k = 0, left = arc.Parts[i].Panels; k < chunks; k++, left -= chunk)
                {
                    var take = k == chunks - 1 ? beats.Count - done : (int)Math.Round(beats.Count * (k + 1) / (double)chunks) - done;
                    jobs.Add((i, Math.Min(chunk, left), k == chunks - 1, beats.Skip(done).Take(Math.Max(0, take)).ToList(), done));
                    done += Math.Max(0, take);
                }
            }
        }

        var panels = new List<EpisodePanel>();
        decimal cost = 0;
        for (var j = 0; j < jobs.Count; j++)
        {
            var (part, count, last, beats, firstBeat) = jobs[j];
            var x = arc.Parts[part];
            var earlier = onlyPart > 1 ? GetEpisode(p, onlyPart - 1)?.Panels : null;
            var sofar = panels.Count == 0 && earlier is { Count: > 0 }
                ? "Story so far (end of the previous part): " + string.Join(" ", earlier.TakeLast(8).Select(q => q.Narration))
                : panels.Count == 0 && part > 0
                ? $"Earlier parts happened as outlined above. Continue directly from where part {part} ended."
                : panels.Count == 0
                ? "Nothing yet: this is the opening, start with a strong hook."
                : "Story so far (last panels): " + string.Join(" ", panels.TakeLast(8).Select(q => q.Narration));
            var beatList = beats.Count == 0
                ? $"Cover this part: {(x.Summary.Length > 0 ? x.Summary : x.Outline)}"
                : "These panels MUST dramatise these beats, in this order, each one shown on the page, not skipped or summarised " +
                  $"away (about {Math.Max(1, count / beats.Count)} panels per beat; give big beats more):\n" +
                  string.Join("\n", beats.Select((b, n) => $"  Beat {firstBeat + n + 1}: {b}")) +
                  (firstBeat > 0 ? $"\nBeats 1 to {firstBeat} of this part are already written; do not repeat them." : "") +
                  (last ? "" : "\nDo not go past the last beat listed here; the rest of this part is written in the next batch.");
            var task = $"NOW WRITE: the next {count} panels of part {part + 1} \"{x.Title}\" at a {x.Pace} pace ({PaceGuide(x.Pace)}).\n" +
                       $"Part outline: {x.Outline}\n" + (x.Summary.Length > 0 ? $"Part summary: {x.Summary}\n" : "") + $"{beatList}\n" +
                       (last && x.EndsOn.Length > 0 ? $"End the last panel on this hook: {x.EndsOn}" : last ? "End the part on a hook." : "Do not end the part yet; stop mid-part with forward momentum.") +
                       "\nFor each panel, set \"beat\" to the number of the beat it shows.";
            var system = baseSystem.Replace(
                $"Write exactly {panelCount} panels that tell a complete, gripping episode with a hook, rising tension and a cliffhanger. ",
                $"Write exactly {count} panels. Follow the story plan; do not skip ahead or repeat earlier panels. ");
            var user = $"{baseUser}\n\nSTORY PLAN SO FAR\n{PlanUpTo(p, arc, part)}\n\n{BibleBefore(await Load(id, default), part + 1)}{sofar}\n\n{task}";
            await Update(id, onlyPart, e => e.Progress = $"Writing the story: part {part + 1} of {arc.Parts.Count} ({panels.Count} panels so far)", 0);
            var (json, c) = await ChatJsonAsync(system, user, default, maxTokens: 4000 + count * 250);
            var written = ParsePanels(json).Take(count).ToList();
            written.ForEach(q => q.Part = part + 1);
            if (beats.Count > 0)
            {
                var all = BeatsOf(x);
                var raw = (json["panels"] as JsonArray ?? []).Where(n => Str(n?["narration"]) is { Length: > 0 }).ToList();
                for (var n = 0; n < written.Count && n < raw.Count; n++)
                {
                    if (int.TryParse(raw[n]?["beat"]?.ToString(), out var b) && b >= 1 && b <= all.Count)
                    {
                        written[n].Beat = $"{b}. {all[b - 1]}";
                    }
                }
            }
            panels.AddRange(written);
            cost += c;
            // At the end of each part (not in a test run), note the facts it established for the parts after it.
            if (last)
            {
                await Update(id, onlyPart, e => e.Progress = $"Updating the story bible after part {part + 1}", 0);
                cost += await CollectFactsAsync(id, part + 1, panels.Where(q => q.Part == part + 1).ToList());
            }
        }
        return (panels, cost);
    }

    /// <param name="maxTokens">
    /// Always set: without it OpenRouter reserves the model's full output limit (e.g. 65,536 tokens) against the
    /// key's spending limit and refuses the call with 402 even when the real cost is cents.
    /// </param>
    private async Task<(JsonNode Json, decimal Cost)> ChatJsonAsync(
        string system, string user, CancellationToken ct, string? model = null, int maxTokens = 4000)
    {
        var extra = new JsonObject { ["max_tokens"] = maxTokens };
        if (model is null)
        {
            extra["reasoning"] = new JsonObject { ["effort"] = models.StoryReasoningEffort };
        }
        var result = await client.ChatAsync(model ?? models.StoryModel, system, user, extra, ct);
        var text = result.Content;
        var start = text.IndexOf('{');
        var end = text.LastIndexOf('}');
        if (start < 0 || end <= start)
        {
            throw new InvalidOperationException("The story model did not return JSON. Try again.");
        }
        try
        {
            var node = JsonNode.Parse(text[start..(end + 1)], documentOptions: new JsonDocumentOptions
            {
                AllowTrailingCommas = true,
                CommentHandling = JsonCommentHandling.Skip,
            });
            return (node ?? new JsonObject(), result.CostUsd);
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException($"The story model returned invalid JSON ({ex.Message}). Try again.");
        }
    }

    private static async Task<T> WithRetry<T>(Func<Task<T>> action)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await action();
            }
            catch (OpenRouterException ex) when (attempt < 3 && (ex.Status == 429 || ex.Status >= 500))
            {
                await Task.Delay(TimeSpan.FromSeconds(5 * attempt));
            }
            catch (HttpRequestException) when (attempt < 3)
            {
                // Dropped connection: try again.
                await Task.Delay(TimeSpan.FromSeconds(5 * attempt));
            }
        }
    }

    /// <summary>Free models allow 20 requests a minute; wait out a 429 up to 3 times.</summary>
    private static async Task<T> WithRateLimitWait<T>(Func<Task<T>> action)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await action();
            }
            catch (OpenRouterException ex) when (attempt <= 3 && (ex.Status == 429 || ex.Status >= 500))
            {
                await Task.Delay(TimeSpan.FromSeconds(ex.Status == 429 ? 65 : 5));
            }
        }
    }

    /// <summary>
    /// Replaces character names in an image description with "character N" (their order among the references) or
    /// "a person", since image providers block famous character and real-person names.
    /// </summary>
    private static string WithoutNames(string text, IEnumerable<Character> all, IList<Character> inPicture)
    {
        foreach (var c in all.Where(c => c.Name.Trim().Length >= 3).OrderByDescending(c => c.Name.Length))
        {
            var k = inPicture.IndexOf(c);
            var label = k >= 0 ? $"character {k + 1}" : "a person";
            var names = new[] { c.Name.Trim() }
                .Concat(c.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(w => w.Length >= 3))
                .Distinct();
            foreach (var n in names)
            {
                text = System.Text.RegularExpressions.Regex.Replace(
                    text, $@"\b{System.Text.RegularExpressions.Regex.Escape(n)}('s)?\b",
                    m => m.Groups[1].Success ? label + "'s" : label,
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            }
        }
        return text;
    }

    private static bool IsModeration(OpenRouterException ex) =>
        ex.Status == 400 && ex.Body.Contains("moderation", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Draws a picture. If the image provider's safety filter blocks it, a cheap model rewords the request (no names,
    /// nothing a filter flags, same scene and style) and it is tried again, then once more without the reference
    /// images. If it is still blocked, the error lists the likely causes in this story.
    /// </summary>
    private async Task<ImageResult> DrawSafeAsync(
        Project p, string prompt, string aspect, string resolution, string quality, IReadOnlyList<string>? refs, CancellationToken ct = default)
    {
        try
        {
            return await client.ImageAsync(models.ImageModel, prompt, aspect, resolution, quality, refs, ct);
        }
        catch (OpenRouterException ex) when (IsModeration(ex))
        {
            Console.WriteLine($"  (image blocked by the provider's content filter; rewording. Prompt was: {prompt})");
        }
        decimal extra = 0;
        var reworded = prompt;
        try
        {
            var (json, cost) = await ChatJsonAsync(
                "An image model's strict safety filter refused this prompt. Rewrite it so the filter accepts it while keeping the " +
                "same scene, composition, art style, characters' looks and mood. Remove any names of real people, celebrities, " +
                "franchises, brands or well-known fictional characters, and any words that hint at them; describe people only by " +
                "appearance. Remove nudity, sexualised or suggestive details, gore and graphic injury; keep anyone who may be under 18 " +
                "fully clothed and in an innocent context. Reply with one JSON object only: {\"prompt\": string}.",
                prompt, ct, maxTokens: 1500);
            extra += cost;
            reworded = Str(json["prompt"]) is { Length: > 20 } r ? r : prompt;
        }
        catch (Exception e) when (e is InvalidOperationException or OpenRouterException or HttpRequestException)
        {
            // Rewording failed; try the remaining fallbacks with the original prompt.
        }
        foreach (var useRefs in new[] { true, false })
        {
            try
            {
                var img = await client.ImageAsync(models.ImageModel, reworded, aspect, resolution, quality, useRefs ? refs : null, ct);
                Console.WriteLine($"  (reworded picture accepted{(useRefs ? "" : " without reference images")})");
                return img with { CostUsd = img.CostUsd + extra };
            }
            catch (OpenRouterException ex) when (IsModeration(ex))
            {
                if (refs is not { Count: > 0 })
                {
                    break;
                }
            }
        }
        throw new InvalidOperationException(BlockedMessage(p, prompt));
    }

    private static string BlockedMessage(Project p, string prompt)
    {
        var causes = new List<string>();
        if (FandomStyles.WorldOf(p.Genre) is { } world)
        {
            causes.Add($"a character named after someone from {world} (rename them, or describe them without the name), " +
                       "or a look that copies a famous character or actor too closely");
        }
        else
        {
            causes.Add("a character named after a famous person or character (rename them)");
        }
        if (p.Characters.Any(c => c.Age < 18) && (!p.Content.YouTubeSafe || p.Content.Romance != "none" || p.Content.RevealingOutfits))
        {
            causes.Add("a character under 18 in a story with mature settings (raise their age, or turn the mature options off)");
        }
        if (p.Content.RevealingOutfits || p.Content.Romance == "explicit")
        {
            causes.Add("revealing outfits or explicit romance (turn those off on the Story tab)");
        }
        if (p.Content.GraphicViolence)
        {
            causes.Add("graphic violence or injuries in the description (soften the picture description)");
        }
        causes.Add("words in the character traits, outfit or picture description that suggest nudity, injury or a real person");
        return "The picture model's safety filter (Black Forest Labs) blocked this picture, even after the app reworded it " +
               "and tried without reference images. The provider gives no reason. Likely causes here: " +
               string.Join("; ", causes) + ".";
    }

    private async Task<Project> Load(string id, CancellationToken ct) =>
        await store.GetAsync(id, ct) ?? throw new KeyNotFoundException($"Project {id} not found.");

    private async Task<string> DataUrl(string id, string file, CancellationToken ct)
    {
        var bytes = await File.ReadAllBytesAsync(store.FilePath(id, file), ct);
        var mime = file.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) ? "image/jpeg" : "image/png";
        return $"data:{mime};base64,{Convert.ToBase64String(bytes)}";
    }

    private static void RequirePremise(Project p)
    {
        if (string.IsNullOrWhiteSpace(p.Premise))
        {
            throw new InvalidOperationException("Write the story premise first.");
        }
    }

    private static string Stamp() => DateTime.UtcNow.ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture);

    private static string? Str(JsonNode? n) => n is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    /// <summary>A boolean, also accepting "true"/"false" strings, which some models send.</summary>
    private static bool? Bool(JsonNode? n) =>
        n is JsonValue v
            ? v.TryGetValue<bool>(out var b) ? b : v.TryGetValue<string>(out var s) && bool.TryParse(s, out var p) ? p : null
            : null;

    private static int? Int(JsonNode? n)
    {
        if (n is not JsonValue v)
        {
            return null;
        }
        if (v.TryGetValue<int>(out var i))
        {
            return i;
        }
        if (v.TryGetValue<double>(out var d))
        {
            return (int)Math.Round(d);
        }
        return v.TryGetValue<string>(out var s) && int.TryParse(s, out var parsed) ? parsed : null;
    }
}
