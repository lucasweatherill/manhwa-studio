using System.Text.RegularExpressions;

namespace Manhwa.Core.Studio;

/// <summary>How the narrator should say a name or made-up word, e.g. "Hae-in" said as "Heh-in".</summary>
public sealed class Pronunciation
{
    public string Word { get; set; } = "";
    public string SayAs { get; set; } = "";
}

/// <summary>
/// Respells words only in the text sent to the voice model. Panel narration, captions and SRT files keep the real
/// spelling.
/// </summary>
public static class Pronouncer
{
    /// <summary>
    /// Replaces each listed word (whole word, any case, longest first) with its spoken spelling, in one pass so a
    /// replacement is never replaced again.
    /// </summary>
    public static string Apply(IEnumerable<Pronunciation>? list, string text)
    {
        var entries = (list ?? [])
            .Select(x => (Word: x.Word.Trim(), SayAs: x.SayAs.Trim()))
            .Where(x => x.Word.Length > 0 && x.SayAs.Length > 0)
            .DistinctBy(x => x.Word, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(x => x.Word.Length)
            .ToList();
        if (entries.Count == 0 || string.IsNullOrEmpty(text))
        {
            return text;
        }
        var sayAs = entries.ToDictionary(x => x.Word, x => x.SayAs, StringComparer.OrdinalIgnoreCase);
        // Not inside a longer word: no letter or digit right before or after (works for words with hyphens or apostrophes).
        var pattern = @"(?<![\p{L}\p{N}])(?:" + string.Join("|", entries.Select(x => Regex.Escape(x.Word))) + @")(?![\p{L}\p{N}])";
        return Regex.Replace(text, pattern, m => sayAs.TryGetValue(m.Value, out var s) ? s : m.Value,
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
    }

    /// <summary>The cleaned list to store: trimmed, no blank rows, one entry per word.</summary>
    public static List<Pronunciation> Clean(IEnumerable<Pronunciation>? list) =>
        (list ?? [])
            .Select(x => new Pronunciation { Word = (x.Word ?? "").Trim(), SayAs = (x.SayAs ?? "").Trim() })
            .Where(x => x.Word.Length > 0)
            .DistinctBy(x => x.Word, StringComparer.OrdinalIgnoreCase)
            .Take(200)
            .ToList();
}
