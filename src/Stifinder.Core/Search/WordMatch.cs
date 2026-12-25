namespace Stifinder.Core.Search;

/// <summary>How well a word in a name answers a word in the question, from 0 to 1.</summary>
internal static class WordMatch
{
    public const double Exact = 1;
    public const double Inflected = 0.95;
    public const double Start = 0.8;
    public const double End = 0.72;
    public const double Inside = 0.62;

    /// <summary>For each letter over eight in a word at the end of a longer one: a "studenterstudievejleder" is a studievejleder.</summary>
    private const double LongWord = 0.03;
    private const double MostForLongWord = 0.18;

    /// <param name="term">What is looked for.</param>
    /// <param name="word">The word in the name, which has the term at <paramref name="at"/>.</param>
    /// <param name="at">Where the term is in the word.</param>
    /// <param name="wholeOnly">Only the word itself and its endings, not longer words that contain it.</param>
    public static double Quality(ReadOnlySpan<char> term, ReadOnlySpan<char> word, int at, bool wholeOnly = false)
    {
        var rest = word[(at + term.Length)..];
        if (at == 0 && rest.IsEmpty)
        {
            return Exact;
        }

        if (!term.ContainsAnyExceptInRange('0', '9'))
        {
            // 2025 begins 20251103, but 12 has nothing to do with 1200.
            return at == 0 && term.Length == 4 && word.Length is 6 or 8 && !word.ContainsAnyExceptInRange('0', '9') ? Start : 0;
        }

        var ends = DanishWords.IsInflection(term, rest);
        if (at == 0 && ends && term.Length >= 3)
        {
            return Inflected;
        }

        if (wholeOnly)
        {
            return 0;
        }

        if (at == 0)
        {
            // Short words begin a lot of words they have nothing to do with.
            return term.Length switch { < 3 => 0.25, 3 => 0.45, _ => Start };
        }

        // The last part says what a compound is: a lejekontrakt is a kontrakt.
        return ends
            ? term.Length switch { < 3 => 0, 3 => 0.4, _ => End + Math.Clamp((term.Length - 8) * LongWord, 0, MostForLongWord) }
            : term.Length switch { < 4 => 0, 4 => 0.3, _ => Inside };
    }

    /// <summary>The best place for a term in one word: where, how many letters, and how good. The ending belongs to the match.</summary>
    public static (int At, int Length, double Quality) Locate(string term, string word)
    {
        var best = (At: 0, Length: 0, Quality: 0.0);
        for (var at = word.IndexOf(term, StringComparison.Ordinal); at >= 0; at = word.IndexOf(term, at + 1, StringComparison.Ordinal))
        {
            var quality = Quality(term, word, at);
            if (quality > best.Quality)
            {
                var end = DanishWords.IsInflection(term, word.AsSpan(at + term.Length)) ? word.Length : at + term.Length;
                best = (at, end - at, quality);
            }
        }

        if (best.Quality <= 0 && DanishWords.Contracted(term) is { } contracted)
        {
            var at = word.IndexOf(contracted, StringComparison.Ordinal);
            if (at >= 0 && DanishWords.IsInflection(contracted, word.AsSpan(at + contracted.Length)))
            {
                best = (at, word.Length - at, at == 0 ? Inflected : End);
            }
        }

        return best;
    }
}
