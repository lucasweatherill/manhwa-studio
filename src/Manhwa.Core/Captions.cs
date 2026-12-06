using System.Globalization;
using System.Text;

namespace Manhwa.Core;

/// <summary>Builds SRT captions from narration lines and their timing.</summary>
public static class Captions
{
    /// <summary>At most this many characters on a caption line; two lines per caption.</summary>
    private const int LineChars = 42;

    public sealed record Cue(double Start, double End, string Text);

    /// <summary>
    /// One narration line per panel, spoken from <c>start</c> for <c>spoken</c> seconds. Long lines are split into
    /// several captions at word boundaries, each shown for a share of the time in proportion to its length.
    /// </summary>
    public static List<Cue> FromLines(IEnumerable<(string Text, double Start, double Spoken)> lines)
    {
        var cues = new List<Cue>();
        foreach (var (text, start, spoken) in lines)
        {
            var chunks = Chunk(text.Trim());
            var totalChars = Math.Max(1, chunks.Sum(c => c.Length));
            var at = start;
            foreach (var chunk in chunks)
            {
                var length = spoken * chunk.Length / totalChars;
                cues.Add(new Cue(at, at + length, Wrap(chunk)));
                at += length;
            }
        }
        return cues;
    }

    /// <summary>
    /// Splits text into pieces that fit two caption lines. Sentences are kept together where they fit, and a long
    /// sentence is split into evenly sized pieces, so no caption is left with a stray word or two.
    /// </summary>
    private static List<string> Chunk(string text)
    {
        const int max = LineChars * 2;
        if (text.Length <= max)
        {
            return [text];
        }
        var sentences = System.Text.RegularExpressions.Regex.Split(text, @"(?<=[.!?])\s+").Where(x => x.Length > 0).ToList();
        var chunks = new List<string>();
        var pending = "";
        foreach (var sentence in sentences)
        {
            if (pending.Length > 0 && pending.Length + 1 + sentence.Length <= max)
            {
                pending += " " + sentence;
                continue;
            }
            if (pending.Length > 0)
            {
                chunks.Add(pending);
            }
            pending = "";
            if (sentence.Length <= max)
            {
                pending = sentence;
                continue;
            }
            var words = sentence.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var pieces = (int)Math.Ceiling(sentence.Length / (double)max);
            var target = sentence.Length / (double)pieces;
            var current = new List<string>();
            foreach (var w in words)
            {
                var joined = string.Join(' ', current.Append(w));
                if (current.Count > 0 && joined.Length > target + 6)
                {
                    chunks.Add(string.Join(' ', current));
                    current.Clear();
                }
                current.Add(w);
            }
            pending = string.Join(' ', current);
        }
        if (pending.Length > 0)
        {
            chunks.Add(pending);
        }
        return chunks;
    }

    /// <summary>Breaks a caption into two balanced lines when it is too long for one.</summary>
    private static string Wrap(string text)
    {
        if (text.Length <= LineChars)
        {
            return text;
        }
        var best = -1;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == ' ' && (best < 0 || Math.Abs(i - text.Length / 2) < Math.Abs(best - text.Length / 2)))
            {
                best = i;
            }
        }
        return best < 0 ? text : text[..best] + "\n" + text[(best + 1)..];
    }

    public static string ToSrt(IEnumerable<Cue> cues)
    {
        var sb = new StringBuilder();
        var n = 1;
        foreach (var c in cues)
        {
            sb.Append(n++).Append('\n')
              .Append(Stamp(c.Start)).Append(" --> ").Append(Stamp(c.End)).Append('\n')
              .Append(c.Text).Append("\n\n");
        }
        return sb.ToString();
    }

    private static string Stamp(double seconds)
    {
        var t = TimeSpan.FromMilliseconds(Math.Round(Math.Max(0, seconds) * 1000));
        return string.Create(CultureInfo.InvariantCulture, $"{(int)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00},{t.Milliseconds:000}");
    }
}
