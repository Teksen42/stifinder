using System.Globalization;
using System.Text;

namespace Stifinder.App.Navigation;

/// <summary>How much a name on the disk looks like one that was typed or pasted a little wrong.</summary>
internal static class NameLikeness
{
    /// <summary>From 0 (nothing in common) to 1 (the same).</summary>
    public static double Of(string typed, string name)
    {
        var (a, b) = (Fold(typed), Fold(name));
        if (a == b)
        {
            return 1;
        }

        // "cv" is "cv.pdf" without its ending, and "rapport.docx" may have become "rapport.pdf".
        var (stemA, stemB) = (Path.GetFileNameWithoutExtension(a), Path.GetFileNameWithoutExtension(b));
        return stemA.Length == 0 || stemB.Length == 0 ? Compare(a, b) : Math.Max(Compare(a, b), 0.95 * Compare(stemA, stemB));
    }

    private static double Compare(string a, string b)
    {
        if (a == b)
        {
            return 1;
        }

        var (shortest, longest) = a.Length < b.Length ? (a, b) : (b, a);
        if ((shortest.Length >= 2 || shortest == a) && longest.StartsWith(shortest, StringComparison.Ordinal))
        {
            return 0.7 + (0.25 * shortest.Length / longest.Length);
        }

        if (shortest.Length >= 4 && longest.Contains(shortest, StringComparison.Ordinal))
        {
            return 0.55 + (0.25 * shortest.Length / longest.Length);
        }

        // One letter in three may be wrong. With more than that it is another word.
        var most = longest.Length / 3;
        var wrong = longest.Length - shortest.Length > most ? int.MaxValue : Edits(a, b);
        return wrong > most ? 0 : 1 - ((double)wrong / longest.Length);
    }

    /// <summary>Letters that are missing, extra or wrong, and neighbours that have changed places.</summary>
    private static int Edits(string a, string b)
    {
        var rows = new int[a.Length + 1, b.Length + 1];
        for (var i = 0; i <= a.Length; i++)
        {
            for (var j = 0; j <= b.Length; j++)
            {
                if (i == 0 || j == 0)
                {
                    rows[i, j] = i + j;
                    continue;
                }

                var changed = rows[i - 1, j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1);
                rows[i, j] = Math.Min(changed, Math.Min(rows[i - 1, j], rows[i, j - 1]) + 1);
                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1])
                {
                    rows[i, j] = Math.Min(rows[i, j], rows[i - 2, j - 2] + 1);
                }
            }
        }

        return rows[a.Length, b.Length];
    }

    /// <summary>Without what is easily written in another way: capitals, accents, and the signs used for a space.</summary>
    private static string Fold(string name)
    {
        var text = new StringBuilder(name.Length);
        foreach (var letter in name.ToLowerInvariant().Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(letter) != UnicodeCategory.NonSpacingMark)
            {
                text.Append(letter is '_' or '-' ? ' ' : letter);
            }
        }

        return text.ToString();
    }
}
