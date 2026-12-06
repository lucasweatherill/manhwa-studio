using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Manhwa.Core.Studio;

public sealed record StudioModels(
    string StoryModel = "z-ai/glm-5.3",
    string StoryReasoningEffort = "low",
    string ImageModel = "black-forest-labs/flux-3-1-image");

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
        const string system =
            "You are the art director for a manhwa YouTube channel. Reply with one JSON object only, no markdown: " +
            "{\"key_scene\": string, \"styles\": [{\"name\": string, \"pitch\": string, \"prompt\": string}]} with exactly 4 styles. " +
            "key_scene: one vivid, calm visual moment from the premise (setting and mood, no violence), one sentence for an image model. " +
            "styles: 4 clearly different art directions that suit the theme. name: 2 to 4 words. pitch: one short sentence for the creator. " +
            "prompt: a complete art-style description for an image model in 30 to 50 words: line work, colour palette, lighting, " +
            "rendering (cel-shaded, painterly, ink-heavy...), mood, and the manhwa or manga look it resembles. No characters, no plot. " +
            Prompts.ContentRules;
        var user = $"Title: {p.Title}\nGenre and themes: {p.Genre}\nNarration style: {p.NarrationStyle}\nPremise: {p.Premise}";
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
        var prompt = $"{style.Prompt}. Scene: {p.KeyScene ?? p.Premise}. {Prompts.ImageGuard}";
        var img = await client.ImageAsync(models.ImageModel, prompt, "16:9", "1K", "low", null, ct);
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
            "\"role\": string, \"sex\": \"Male\"|\"Female\", \"age\": number, \"race\": string, \"hair_colour\": string, " +
            "\"eye_colour\": string, \"height_cm\": number, \"body_style\": \"Petite\"|\"Slim\"|\"Average\"|\"Athletic\"|\"Muscular\"|\"Stocky\"|\"Heavy-set\", " +
            "\"traits\": string, \"outfit\": string}]}. " +
            $"Propose 3 to {Math.Min(5, room)} main characters that the story needs. " +
            "outfit: their everyday clothing, designed from the story's setting, era, climate and genre, in one phrase. " +
            "traits: 2 to 4 short visual or personality tags. " + Prompts.ContentRules;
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
            EyeColour = Str(c?["eye_colour"]) ?? "Brown",
            HeightCm = Math.Clamp(Int(c?["height_cm"]) ?? 175, 140, 210),
            BodyStyle = Str(c?["body_style"]) ?? "Average",
            Traits = Str(c?["traits"]) ?? "",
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
                "setting, era, climate and genre, in one phrase. " + Prompts.ContentRules,
                $"Genre and themes: {p.Genre}\nPremise: {p.Premise}\nCharacter: {c.Describe()}, role: {c.Role}", ct);
            c.Outfit = Str(json["outfit"]) ?? "";
            cost += outfitCost;
        }

        var refs = style.SampleFile is { } sample ? new List<string> { await DataUrl(id, sample, ct) } : null;
        var prompt =
            $"{style.Prompt}. Character reference portrait of {c.Describe()}. Upper body, facing the viewer, neutral expression, " +
            $"plain light grey background, drawn in the same art style as the reference image. {Prompts.ImageGuard}";
        var img = await client.ImageAsync(models.ImageModel, prompt, "3:4", "1K", "low", refs, ct);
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
                target.PoseSheetFile = null;
                target.OutfitSheetFile = null;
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
            "distinct in silhouette and colour from the other outfits. " + Prompts.ContentRules,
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

    /// <summary>
    /// Draws one page of the character sheet at 2K from the accepted portrait and the style sample:
    /// "poses" = turnaround, expressions and action poses; "outfits" = full body in every outfit, left to right.
    /// </summary>
    public async Task<Project> DrawSheetAsync(string id, string characterId, string page, CancellationToken ct = default)
    {
        var p = await Load(id, ct);
        var style = p.Style ?? throw new InvalidOperationException("Choose an art style first.");
        var c = p.Characters.FirstOrDefault(x => x.Id == characterId) ?? throw new KeyNotFoundException("No such character.");
        if (c.PortraitFile is null || !c.PortraitApproved)
        {
            throw new InvalidOperationException("Accept a portrait first; the sheet is drawn from it.");
        }
        var refs = new List<string> { await DataUrl(id, c.PortraitFile, ct) };
        if (style.SampleFile is { } sample)
        {
            refs.Add(await DataUrl(id, sample, ct));
        }

        string prompt;
        if (page == "poses")
        {
            prompt =
                $"{style.Prompt}. Character model sheet of {c.Describe()}. The same person as the first reference image, " +
                "in the art style of the second. Plain light grey background, evenly spaced, no overlap. " +
                "Top row: full-body turnaround, front view, three-quarter view, side view and back view, standing relaxed. " +
                "Bottom left: six head-and-shoulders expressions: neutral, smiling, angry, shocked, sad, determined. " +
                "Bottom right: three full-body action poses that suit their role: walking, running, and a dynamic signature pose. " +
                $"Identical face, hair, body proportions and outfit in every drawing. {Prompts.ImageGuard}";
        }
        else if (page == "outfits")
        {
            var outfits = c.AllOutfits;
            if (outfits.Count < 2)
            {
                throw new InvalidOperationException("Add or suggest some outfits first.");
            }
            var list = string.Join("; ", outfits.Select((o, i) => $"{i + 1}) {o.Description}"));
            prompt =
                $"{style.Prompt}. Outfit sheet: {outfits.Count} full-body front views of the same character standing side by side, " +
                $"left to right, each wearing a different outfit: {list}. Character: {c.Describe(null)}. " +
                "The same person as the first reference image, in the art style of the second. Identical face, hair and body " +
                $"proportions in every figure, neutral standing pose, plain light grey background, evenly spaced. {Prompts.ImageGuard}";
        }
        else
        {
            throw new ArgumentException("Page must be poses or outfits.");
        }

        var img = await client.ImageAsync(models.ImageModel, prompt, "16:9", "2K", "low", refs, ct);
        var file = $"sheet-{page}-{c.Id}-{Stamp()}.png";
        await File.WriteAllBytesAsync(store.FilePath(id, file), img.Bytes, ct);
        return await store.UpdateAsync(id, x =>
        {
            if (x.Characters.FirstOrDefault(y => y.Id == characterId) is { } target)
            {
                if (page == "poses")
                {
                    target.PoseSheetFile = file;
                }
                else
                {
                    target.OutfitSheetFile = file;
                }
            }
            x.SpentUsd += img.CostUsd;
        }, ct);
    }

    // ---------- Episode ----------

    public bool IsRunning(string id) => _episodes.TryGetValue(id, out var t) && !t.IsCompleted;

    public async Task<Project> StartEpisodeAsync(string id, string mode, bool audioOnly = false, CancellationToken ct = default)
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
        var panelCount = mode == "full" ? p.FullPanelCount : TestPanels;
        var updated = await store.UpdateAsync(id, x => x.Episode = new Episode
        {
            Mode = mode == "full" ? "full" : "test",
            AudioOnly = audioOnly,
            Status = "story",
            Progress = "Writing the story",
            PanelCount = panelCount,
        }, ct);
        _episodes[id] = Task.Run(() => RunEpisodeAsync(id, panelCount, audioOnly));
        return updated;
    }

    private async Task RecordNarrationAsync(string id, List<EpisodePanel> panels)
    {
        var voiceSettings = settings.Load();
        for (var i = 0; i < panels.Count; i++)
        {
            var speech = await WithRateLimitWait(() => client.SpeechAsync(voiceSettings.VoiceModel, panels[i].Narration, voiceSettings.Voice));
            var file = $"ep-voice-{i + 1:000}.mp3";
            await File.WriteAllBytesAsync(store.FilePath(id, file), speech.Bytes);
            var n = i + 1;
            await Update(id, e =>
            {
                e.Panels[n - 1].AudioFile = file;
                e.Progress = $"Recording narration {n}/{panels.Count}";
            }, speech.CostUsd ?? 0);
        }
    }

    private async Task RunEpisodeAsync(string id, int panelCount, bool audioOnly)
    {
        try
        {
            var p = await Load(id, default);
            var style = p.Style;

            // 1. Story
            var system =
                "You are a manhwa story planner and narrator for a YouTube recap channel. Reply with one JSON object only, no markdown: " +
                "{\"title\": string, \"panels\": [{\"shot\": \"wide\"|\"medium\"|\"close-up\", \"characters\": [string], " +
                "\"outfits\": {character name: outfit name}, " +
                "\"image_prompt\": string, \"narration\": string}]}. " +
                $"Write exactly {panelCount} panels that tell a complete, gripping episode with a hook, rising tension and a cliffhanger. " +
                "characters: names of the defined characters visible in the panel (max 4, can be empty). " +
                "outfits: for each character in the panel, the name of one of their listed outfits that fits the scene; " +
                "keep outfits consistent within a scene and change them only when the story moves to a new time or place. " +
                "image_prompt: what is visible in the panel (setting, action, expressions, camera), in English, no dialogue, no text. " +
                $"narration: {Math.Max(8, p.WordsPerPanel - 3)} to {p.WordsPerPanel + 3} words of narration in this style: {Prompts.Narration(p.NarrationStyle)} " +
                "in present tense, written to be read aloud. " + Prompts.ContentRules;
            var cast = p.Characters.Count == 0
                ? "No predefined characters."
                : string.Join("\n", p.Characters.Select(c =>
                    $"- {c.Describe(null)} (role: {c.Role}). Outfits: " +
                    string.Join("; ", c.AllOutfits.Select(o => $"\"{o.Name}\" = {o.Description}"))));
            var user = $"Title: {p.Title}\nGenre and themes: {p.Genre}\nPremise: {p.Premise}\nMain characters:\n{cast}";
            var (json, storyCost) = await ChatJsonAsync(system, user, default);

            var panels = (json["panels"] as JsonArray ?? []).Select(n => new EpisodePanel
            {
                Shot = Str(n?["shot"]) ?? "medium",
                Characters = (n?["characters"] as JsonArray ?? []).Select(Str).OfType<string>().ToList(),
                ImagePrompt = Str(n?["image_prompt"]) ?? "",
                Narration = Str(n?["narration"]) ?? "",
                Outfits = (n?["outfits"] as JsonObject ?? [])
                    .Select(kv => (kv.Key, Value: Str(kv.Value)))
                    .Where(kv => kv.Value is not null)
                    .ToDictionary(kv => kv.Key, kv => kv.Value!, StringComparer.OrdinalIgnoreCase),
            }).Where(x => x.Narration.Length > 0).ToList();
            if (panels.Count == 0)
            {
                throw new InvalidOperationException("The story model returned no panels.");
            }
            await Update(id, e =>
            {
                e.Title = Str(json["title"]) ?? p.Title;
                e.Panels = panels;
                e.PanelCount = panels.Count;
                e.Status = audioOnly ? "voice" : "images";
                e.Progress = audioOnly ? $"Recording narration 0/{panels.Count}" : $"Drawing panels 0/{panels.Count}";
            }, storyCost);

            if (audioOnly)
            {
                await RecordNarrationAsync(id, panels);
                await Update(id, e => { e.Status = "video"; e.Progress = "Joining the narration"; }, 0);
                var dir = Directory.CreateDirectory(Path.Combine(store.Folder(id), "work")).FullName;
                var parts = new List<string>();
                for (var i = 0; i < panels.Count; i++)
                {
                    var voice = store.FilePath(id, $"ep-voice-{i + 1:000}.mp3");
                    var wav = Path.Combine(dir, $"audio{i + 1:000}.wav");
                    await ffmpeg.PadAudioAsync(voice, await ffmpeg.GetDurationSecondsAsync(voice) + 0.4, wav);
                    parts.Add(wav);
                }
                var joined = Path.Combine(dir, "narration.wav");
                await ffmpeg.ConcatAsync(parts, joined);
                var mp3 = $"episode-{Stamp()}.mp3";
                await ffmpeg.EncodeMp3Async(joined, store.FilePath(id, mp3));
                var secs = await ffmpeg.GetDurationSecondsAsync(store.FilePath(id, mp3));
                await Update(id, e =>
                {
                    e.AudioFile = mp3;
                    e.VideoSeconds = secs;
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
            var styleRef = style.SampleFile is { } s ? await DataUrl(id, s, default) : null;
            var portraitRefs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var c in p.Characters.Where(c => c.PortraitFile is not null))
            {
                portraitRefs[c.Name] = await DataUrl(id, c.PortraitFile!, default);
            }
            var outfitSheetRefs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var c in p.Characters.Where(c => c.OutfitSheetFile is not null))
            {
                outfitSheetRefs[c.Name] = await DataUrl(id, c.OutfitSheetFile!, default);
            }
            var drawn = 0;
            using var gate = new SemaphoreSlim(3);
            await Task.WhenAll(panels.Select(async (panel, i) =>
            {
                await gate.WaitAsync();
                try
                {
                    var inPanel = p.Characters
                        .Where(c => panel.Characters.Any(n => n.Contains(c.Name, StringComparison.OrdinalIgnoreCase) ||
                                                              c.Name.Contains(n, StringComparison.OrdinalIgnoreCase)))
                        .Take(4)
                        .ToList();
                    var refs = new List<string>();
                    if (styleRef is not null)
                    {
                        refs.Add(styleRef);
                    }
                    // Portrait for every character first; outfit sheets after, while there's room (max 10 references).
                    refs.AddRange(inPanel.Where(c => portraitRefs.ContainsKey(c.Name)).Select(c => portraitRefs[c.Name]));
                    foreach (var c in inPanel.Where(c => outfitSheetRefs.ContainsKey(c.Name)))
                    {
                        if (refs.Count < 10)
                        {
                            refs.Add(outfitSheetRefs[c.Name]);
                        }
                    }
                    string OutfitFor(Character c) =>
                        (panel.Outfits.FirstOrDefault(kv => kv.Key.Contains(c.Name, StringComparison.OrdinalIgnoreCase) ||
                                                            c.Name.Contains(kv.Key, StringComparison.OrdinalIgnoreCase)).Value is { } name
                            ? c.FindOutfit(name)?.Description
                            : null) ?? c.Outfit;
                    var who = inPanel.Count == 0
                        ? ""
                        : " Characters: " + string.Join("; ", inPanel.Select(c => c.Describe(OutfitFor(c)))) +
                          ". Each character must match their reference portrait (face, hair, body); clothing as described.";
                    var prompt = $"{style.Prompt}. {panel.Shot} shot. {panel.ImagePrompt}.{who} {Prompts.ImageGuard}";
                    var quality = inPanel.Count >= 2 ? "high" : "low";
                    var img = await WithRetry(() => client.ImageAsync(models.ImageModel, prompt, "16:9", "1K", quality, refs));
                    var file = $"ep-panel-{i + 1:000}.png";
                    await File.WriteAllBytesAsync(store.FilePath(id, file), img.Bytes);
                    var done = Interlocked.Increment(ref drawn);
                    await Update(id, e =>
                    {
                        e.Panels[i].ImageFile = file;
                        e.Progress = $"Drawing panels {done}/{panels.Count}";
                    }, img.CostUsd);
                }
                finally
                {
                    gate.Release();
                }
            }));

            // 3. Narration, one line per panel, in the voice chosen on the Voices page.
            await Update(id, e => { e.Status = "voice"; e.Progress = $"Recording narration 0/{panels.Count}"; }, 0);
            await RecordNarrationAsync(id, panels);

            // 4. Video
            await Update(id, e => { e.Status = "video"; e.Progress = "Rendering the 1080p video"; }, 0);
            var work = Directory.CreateDirectory(Path.Combine(store.Folder(id), "work")).FullName;
            var clips = new List<string>();
            var waves = new List<string>();
            for (var i = 0; i < panels.Count; i++)
            {
                var seconds = await ffmpeg.GetDurationSecondsAsync(store.FilePath(id, $"ep-voice-{i + 1:000}.mp3")) + 0.4;
                var clip = Path.Combine(work, $"clip{i + 1:000}.mp4");
                var wav = Path.Combine(work, $"audio{i + 1:000}.wav");
                await ffmpeg.StillToClipAsync(store.FilePath(id, $"ep-panel-{i + 1:000}.png"), seconds, clip);
                await ffmpeg.PadAudioAsync(store.FilePath(id, $"ep-voice-{i + 1:000}.mp3"), seconds, wav);
                clips.Add(clip);
                waves.Add(wav);
                var n = i + 1;
                await Update(id, e => e.Progress = $"Rendering the 1080p video {n}/{panels.Count}", 0);
            }
            var video = Path.Combine(work, "video.mp4");
            var audio = Path.Combine(work, "narration.wav");
            await ffmpeg.ConcatAsync(clips, video);
            await ffmpeg.ConcatAsync(waves, audio);
            var output = $"episode-{Stamp()}.mp4";
            await ffmpeg.MuxAsync(video, audio, store.FilePath(id, output));
            var length = await ffmpeg.GetDurationSecondsAsync(store.FilePath(id, output));

            await Update(id, e =>
            {
                e.VideoFile = output;
                e.VideoSeconds = length;
                e.Status = "done";
                e.Progress = "Done";
                e.FinishedAt = DateTimeOffset.UtcNow;
            }, 0);
        }
        catch (Exception ex)
        {
            await Update(id, e =>
            {
                e.Status = "failed";
                e.Error = ex.Message;
                e.FinishedAt = DateTimeOffset.UtcNow;
            }, 0);
        }
    }

    // ---------- Helpers ----------

    private Task Update(string id, Action<Episode> change, decimal cost) =>
        store.UpdateAsync(id, p =>
        {
            if (p.Episode is { } e)
            {
                change(e);
                e.CostUsd += cost;
            }
            p.SpentUsd += cost;
        });

    private async Task<(JsonNode Json, decimal Cost)> ChatJsonAsync(string system, string user, CancellationToken ct)
    {
        var extra = new JsonObject { ["reasoning"] = new JsonObject { ["effort"] = models.StoryReasoningEffort } };
        var result = await client.ChatAsync(models.StoryModel, system, user, extra, ct);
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
