using System.Text;
using Stifinder.Core.Model;
using Stifinder.Core.Text;

namespace Stifinder.Core.Search;

/// <summary>Cuts the piece out of a text that shows why the file was found.</summary>
internal static class Snippets
{
    public const int Length = 220;
    private const int LongestText = 400_000;
    private const int PlacesPerTerm = 40;

    /// <param name="groups">For each thing asked for, the ways it can be written, normalized.</param>
    /// <returns>Null when none of the words are in the text.</returns>
    public static (string Text, IReadOnlyList<TextSpan> Highlights)? Make(string text, IReadOnlyList<IReadOnlyList<string>> groups)
    {
        if (text.Length > LongestText)
        {
            text = text[..LongestText];
        }

        var places = Places(text, groups);
        if (places.Count == 0)
        {
            return null;
        }

        var start = Math.Max(0, Best(places) - 40);
        var end = Math.Min(text.Length, start + Length);
        start = Math.Max(0, Math.Min(start, end - Length));
        var snippet = OneLine(text, ToWordStart(text, start), ToWordEnd(text, end));
        return (snippet, Highlight(snippet, groups));
    }

    /// <summary>The first line or two of a text, for showing what a file is about.</summary>
    public static string Beginning(string text, int length) => OneLine(text, 0, ToWordEnd(text, Math.Min(text.Length, length)));

    public static List<TextSpan> Highlight(string text, IReadOnlyList<IReadOnlyList<string>> groups)
    {
        var mapped = TextNormalizer.NormalizeWithMap(text);
        var spans = new List<TextSpan>();
        foreach (var term in groups.SelectMany(group => group))
        {
            for (var at = mapped.Text.IndexOf(term, StringComparison.Ordinal); at >= 0; at = mapped.Text.IndexOf(term, at + 1, StringComparison.Ordinal))
            {
                if (at > 0 && char.IsLetterOrDigit(mapped.Text[at - 1]))
                {
                    continue;
                }

                var end = at + term.Length;
                while (end < mapped.Text.Length && char.IsLetterOrDigit(mapped.Text[end]))
                {
                    end++;
                }

                if (term.Length >= 4 || DanishWords.IsInflection(term, mapped.Text.AsSpan((at + term.Length)..end)))
                {
                    spans.Add(mapped.ToOriginal(at, end - at));
                }
            }
        }

        return Merge(spans);
    }

    public static List<TextSpan> Merge(List<TextSpan> spans)
    {
        var merged = new List<TextSpan>();
        foreach (var span in spans.Where(span => span.Length > 0).OrderBy(span => span.Start).ThenByDescending(span => span.Length))
        {
            if (merged.Count > 0 && span.Start <= merged[^1].Start + merged[^1].Length)
            {
                var last = merged[^1];
                merged[^1] = new TextSpan(last.Start, Math.Max(last.Start + last.Length, span.Start + span.Length) - last.Start);
            }
            else
            {
                merged.Add(span);
            }
        }

        return merged;
    }

    /// <summary>
    /// Where the words are in the text as it is written. Normalizing a whole book for one line would be slow,
    /// so the words are written back with æ, ø and å instead.
    /// </summary>
    private static List<(int At, int Group)> Places(string text, IReadOnlyList<IReadOnlyList<string>> groups)
    {
        var places = new List<(int At, int Group)>();
        for (var group = 0; group < groups.Count; group++)
        {
            foreach (var term in groups[group].SelectMany(Spellings))
            {
                var found = 0;
                for (var at = text.IndexOf(term, StringComparison.OrdinalIgnoreCase);
                    at >= 0 && found < PlacesPerTerm;
                    at = at + 1 < text.Length ? text.IndexOf(term, at + 1, StringComparison.OrdinalIgnoreCase) : -1)
                {
                    var end = at + term.Length;
                    var isWhole = end >= text.Length || !char.IsLetterOrDigit(text[end]);
                    if ((at == 0 || !char.IsLetterOrDigit(text[at - 1])) && (term.Length >= 4 || isWhole))
                    {
                        places.Add((at, group));
                        found++;
                    }
                }
            }
        }

        places.Sort();
        return places;
    }

    /// <summary>The place with most of the things asked for close by, and the first of those.</summary>
    private static int Best(List<(int At, int Group)> places)
    {
        var best = places[0].At;
        var most = 0;
        for (var i = 0; i < places.Count; i++)
        {
            var seen = new HashSet<int>();
            var count = 0;
            for (var j = i; j < places.Count && places[j].At - places[i].At < Length - 60; j++)
            {
                seen.Add(places[j].Group);
                count++;
            }

            var value = (seen.Count * 100) + Math.Min(count, 10);
            if (value > most)
            {
                most = value;
                best = places[i].At;
            }
        }

        return best;
    }

    private static List<string> Spellings(string term)
    {
        List<string> spellings = [term];
        foreach (var (plain, danish) in ((string, string)[])[("aa", "å"), ("ae", "æ"), ("oe", "ø")])
        {
            if (term.Contains(plain, StringComparison.Ordinal))
            {
                spellings.AddRange([.. spellings.Select(spelling => spelling.Replace(plain, danish, StringComparison.Ordinal))]);
            }
        }

        return spellings;
    }

    private static int ToWordStart(string text, int at)
    {
        for (var i = at; at > 0 && i < Math.Min(text.Length, at + 25); i++)
        {
            if (char.IsWhiteSpace(text[i]))
            {
                return i + 1;
            }
        }

        return at;
    }

    private static int ToWordEnd(string text, int at)
    {
        for (var i = at; at < text.Length && i > Math.Max(0, at - 25); i--)
        {
            if (char.IsWhiteSpace(text[i]))
            {
                return i;
            }
        }

        return at;
    }

    private static string OneLine(string text, int start, int end)
    {
        var line = new StringBuilder(end - start + 4);
        foreach (var c in text.AsSpan(start, Math.Max(0, end - start)))
        {
            if (!char.IsWhiteSpace(c) && !char.IsControl(c))
            {
                line.Append(c);
            }
            else if (line.Length > 0 && line[^1] != ' ')
            {
                line.Append(' ');
            }
        }

        var clean = line.ToString().Trim();
        return (start > 0 ? "…" : "") + clean + (end < text.Length ? "…" : "");
    }
}
