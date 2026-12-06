using System.Text.RegularExpressions;

namespace Manhwa.Core.Studio;

/// <summary>A stretch of a panel's narration and who reads it (null voice = the narrator's voice).</summary>
public sealed record VoiceSegment(string Text, string? Speaker, string? Voice);

/// <summary>Splits narration into narrator and quoted character lines, so each can be read in its own voice.</summary>
public static partial class CharacterVoices
{
    [GeneratedRegex("\"([^\"]+)\"|“([^”]+)”")]
    private static partial Regex Quote();

    [GeneratedRegex(@"[\p{L}\p{N}]")]
    private static partial Regex Spoken();

    /// <summary>
    /// The narration in reading order. Quoted lines go to their speaker if that character has a voice; everything else,
    /// and every line when character voices are off, goes to the narrator. Neighbouring stretches in the same voice are
    /// joined, so a panel with no voiced dialogue is exactly one segment.
    /// </summary>
    public static List<VoiceSegment> Split(Project p, EpisodePanel panel)
    {
        var whole = new List<VoiceSegment> { new(panel.Narration, null, null) };
        if (!p.CharacterVoices || panel.Speakers.Count == 0)
        {
            return whole;
        }
        var raw = new List<VoiceSegment>();
        var at = 0;
        var q = 0;
        foreach (Match m in Quote().Matches(panel.Narration))
        {
            raw.Add(new(panel.Narration[at..m.Index], null, null));
            var name = q < panel.Speakers.Count ? panel.Speakers[q] : null;
            var who = name is null ? null : Find(p, name);
            raw.Add(who?.Voice is { Length: > 0 } v
                ? new(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value, who.Name, v)
                : new(m.Value, null, null));
            at = m.Index + m.Length;
            q++;
        }
        raw.Add(new(panel.Narration[at..], null, null));

        var merged = new List<VoiceSegment>();
        foreach (var s in raw)
        {
            if (merged.Count > 0 && merged[^1].Voice == s.Voice)
            {
                merged[^1] = merged[^1] with { Text = merged[^1].Text + s.Text };
            }
            else
            {
                merged.Add(s);
            }
        }
        var result = merged
            .Select(s => s with { Text = s.Text.Trim() })
            .Where(s => Spoken().IsMatch(s.Text))
            .ToList();
        return result.Count == 0 ? whole : result;
    }

    /// <summary>Matches a speaker name to a character: whole name, then first name.</summary>
    public static Character? Find(Project p, string name)
    {
        name = name.Trim();
        return p.Characters.FirstOrDefault(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            ?? p.Characters.FirstOrDefault(c =>
                c.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Equals(
                    name.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(), StringComparison.OrdinalIgnoreCase) == true);
    }

    /// <summary>Extra instructions for the writer when character voices are on.</summary>
    public static string WriterRule(Project p)
    {
        var voiced = p.Characters.Where(c => c.Voice is { Length: > 0 } && c.Name.Length > 0).Select(c => c.Name).ToList();
        if (!p.CharacterVoices || voiced.Count == 0)
        {
            return "";
        }
        return " DIALOGUE: these characters have their own voice actors: " + string.Join(", ", voiced) + ". " +
               "In roughly one panel in three, let one of them say one short, punchy line (at most 12 words) inside the " +
               "narration, in straight double quotes, e.g. Jin steps forward. \"Not today.\" The rest stays narration. " +
               "Never use double quotes for anything else. For every panel add \"speakers\": the names of who says each " +
               "quoted line, in order ([] when nobody speaks).";
    }
}
