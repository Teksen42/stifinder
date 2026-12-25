using System.Globalization;
using System.Text;
using Stifinder.Core.Text;

namespace Stifinder.Core.Search;

/// <summary>A word in a name, normalized, and where it stands in the original.</summary>
/// <param name="IsPart">False when the word is a run such as "KontraktNovafikt" whose parts are also listed.</param>
internal readonly record struct NameWord(string Text, int Start, int Length, bool IsPart);

/// <summary>
/// Splits names the way people build them: "KontraktNovafikt_2026" is kontrakt, novafikt and 2026.
/// The unsplit run is kept as well, so "P3", "iPhone" and "uge47" can be found as they are written.
/// </summary>
internal static class NameTokenizer
{
    public static List<NameWord> Tokenize(string name)
    {
        var words = new List<NameWord>();
        var at = 0;
        while (at < name.Length)
        {
            if (!IsWordCharacter(name[at]))
            {
                at++;
                continue;
            }

            var end = at + 1;
            while (end < name.Length && IsWordCharacter(name[end]))
            {
                end++;
            }

            AddRun(words, name, at, end);
            at = end;
        }

        return words;
    }

    /// <summary>The name without its extension. ".gitignore" is all name.</summary>
    public static string WithoutExtension(string name, string extension) =>
        extension.Length > 0 && name.Length > extension.Length + 1 && name[^(extension.Length + 1)] == '.' ? name[..^(extension.Length + 1)] : name;

    private static void AddRun(List<NameWord> words, string name, int start, int end)
    {
        var first = words.Count;
        var from = start;
        for (var i = start + 1; i <= end; i++)
        {
            if (i < end && !IsBoundary(name, from, i, end))
            {
                continue;
            }

            if (i == end && from == start)
            {
                break; // the run is one word
            }

            if (i - from > 1 || char.IsAsciiDigit(name[from]))
            {
                words.Add(new NameWord(Normalize(name.AsSpan(from, i - from)), from, i - from, true));
            }

            from = i;
        }

        words.Insert(first, new NameWord(Normalize(name.AsSpan(start, end - start)), start, end - start, words.Count == first));
    }

    /// <summary>True when a new word begins at <paramref name="at"/> in the run.</summary>
    private static bool IsBoundary(string name, int from, int at, int end)
    {
        var before = name[at - 1];
        var here = name[at];
        if (char.IsDigit(here) != char.IsDigit(before))
        {
            // "P3" and "V1" are one word. "Kontrakt2026" is two.
            return char.IsDigit(before) ? char.IsLetter(here) : at - from >= 3;
        }

        return char.IsUpper(here) && (char.IsLower(before) || (char.IsUpper(before) && at + 1 < end && char.IsLower(name[at + 1])));
    }

    /// <summary>The same as <see cref="TextNormalizer.Normalize"/>, with a short cut for the many words that only need lower case.</summary>
    private static string Normalize(ReadOnlySpan<char> word) =>
        Ascii.IsValid(word) ? string.Create(word.Length, word, (letters, source) => Ascii.ToLower(source, letters, out _)) : TextNormalizer.Normalize(word.ToString());

    private static bool IsWordCharacter(char c) =>
        char.IsLetterOrDigit(c) || (c >= 128 && CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark);
}
