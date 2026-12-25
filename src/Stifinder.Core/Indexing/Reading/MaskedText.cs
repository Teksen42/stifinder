using System.Text;

namespace Stifinder.Core.Indexing;

/// <summary>
/// Text without personal numbers. The database takes nothing else, so a text cannot be stored without having been
/// through <see cref="CprMasker"/>.
/// </summary>
internal sealed class MaskedText
{
    /// <summary>More than the longest way a personal number is recognized in.</summary>
    internal const int LongestNumber = 160;

    private MaskedText(string value) => Value = value;

    public static MaskedText Empty { get; } = new("");

    public string Value { get; }

    public bool HasContent => Value.AsSpan().IndexOfAnyExcept(" \n") >= 0;

    /// <param name="cut">
    /// The text was longer than what we read. Its end may then be the first half of a personal number, so the end is dropped.
    /// </param>
    public static MaskedText From(string raw, int maxCharacters = int.MaxValue, bool cut = false)
    {
        // Masked before tidying, because wide gaps between columns say something, and after, because tidying brings digits closer.
        var masked = CprMasker.Mask(raw);
        if (cut)
        {
            masked = masked[..Math.Max(0, masked.Length - LongestNumber)];
        }

        masked = CprMasker.Mask(Tidy(masked));
        return new MaskedText(masked.Length > maxCharacters ? masked[..maxCharacters] : masked);
    }

    /// <summary>One space between words, at most one empty line, and no characters that cannot be seen.</summary>
    private static string Tidy(string text)
    {
        var result = new StringBuilder(text.Length);
        var space = false;
        var lines = 0;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '\n' || (c == '\r' && (i + 1 == text.Length || text[i + 1] != '\n')) || c is '\v' or '\f' or '\u2028' or '\u2029')
            {
                lines++;
                space = false;
            }
            else if (char.IsWhiteSpace(c) || char.IsControl(c))
            {
                space = c != '\r' || space;
            }
            else if (c is '\u200B' or '\u200C' or '\u200D' or '\u2060' or '\uFEFF' || (c == '\u00AD' && IsBetweenLetters(text, i)))
            {
                // Invisible, and in the middle of a word it would hide the word from the search.
            }
            else
            {
                if (lines > 0 && result.Length > 0)
                {
                    result.Append('\n', Math.Min(lines, 2));
                }
                else if (space && result.Length > 0)
                {
                    result.Append(' ');
                }

                lines = 0;
                space = false;
                AppendLetter(result, c);
            }
        }

        return result.ToString();
    }

    private static bool IsBetweenLetters(string text, int i) =>
        i > 0 && char.IsLetter(text[i - 1]) && (i + 1 == text.Length || !char.IsDigit(text[i + 1]));

    /// <summary>PDFs print "fi" and "fl" as one sign, and nobody searches for that sign. Some of them write å as a ring and an a.</summary>
    private static void AppendLetter(StringBuilder result, char c)
    {
        const char Ring = '\u02DA';
        if (c is 'a' or 'A' && result.Length > 0 && (result[^1] == Ring || (result[^1] == ' ' && result.Length > 1 && result[^2] == Ring)))
        {
            result.Length -= result[^1] == Ring ? 1 : 2;
            result.Append(c == 'a' ? 'å' : 'Å');
            return;
        }

        switch (c)
        {
            case '\uFB00': result.Append("ff"); break;
            case '\uFB01': result.Append("fi"); break;
            case '\uFB02': result.Append("fl"); break;
            case '\uFB03': result.Append("ffi"); break;
            case '\uFB04': result.Append("ffl"); break;
            default: result.Append(c); break;
        }
    }
}
