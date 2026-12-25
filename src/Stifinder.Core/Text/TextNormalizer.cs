using System.Globalization;
using System.Text;
using Stifinder.Core.Model;

namespace Stifinder.Core.Text;

/// <summary>Normalized text together with the place each character came from, so hits can be highlighted in the original.</summary>
public sealed class MappedText(string text, int[] origin, int originalLength)
{
    public string Text { get; } = text;

    public TextSpan ToOriginal(int start, int length)
    {
        if (length <= 0 || start < 0 || start + length > origin.Length)
        {
            return new TextSpan(0, 0);
        }

        var from = origin[start];
        var last = origin[start + length - 1];

        // Skip to the first character that belongs to the next letter, so combining marks follow their letter.
        var end = originalLength;
        for (var i = start + length; i < origin.Length; i++)
        {
            if (origin[i] > last)
            {
                end = origin[i];
                break;
            }
        }

        return new TextSpan(from, end - from);
    }
}

/// <summary>
/// Writes text one way, so "Håndbog", "HAANDBOG" and "håndbog" with a combining ring are equal.
/// The index and the questions go through the same method.
/// </summary>
public static class TextNormalizer
{
    public static string Normalize(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var result = new StringBuilder(text.Length + 8);
        Walk(text, (letters, _) => result.Append(letters));
        return result.ToString();
    }

    public static MappedText NormalizeWithMap(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var result = new StringBuilder(text.Length + 8);
        var origin = new List<int>(text.Length + 8);
        Walk(text, (letters, index) =>
        {
            result.Append(letters);
            for (var i = 0; i < letters.Length; i++)
            {
                origin.Add(index);
            }
        });
        return new MappedText(result.ToString(), [.. origin], text.Length);
    }

    /// <summary>The words of a text in normalized form, in the order they come.</summary>
    public static IReadOnlyList<string> Words(string text)
    {
        var normalized = Normalize(text);
        var words = new List<string>();
        var start = -1;
        for (var i = 0; i <= normalized.Length; i++)
        {
            var inWord = i < normalized.Length && char.IsLetterOrDigit(normalized[i]);
            if (inWord && start < 0)
            {
                start = i;
            }
            else if (!inWord && start >= 0)
            {
                words.Add(normalized[start..i]);
                start = -1;
            }
        }

        return words;
    }

    private static void Walk(string text, Action<string, int> emit)
    {
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c < 128)
            {
                emit(char.ToLowerInvariant(c).ToString(), i);
                continue;
            }

            if (c == '\u030A' && i > 0 && text[i - 1] is 'a' or 'A')
            {
                emit("a", i - 1); // a + ring is å, which is written aa
                continue;
            }

            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            emit(Fold(char.ToLowerInvariant(c)), i);
        }
    }

    private static string Fold(char c)
    {
        switch (c)
        {
            case 'æ' or 'ä': return "ae";
            case 'ø' or 'ö': return "oe";
            case 'å': return "aa";
            case 'ß': return "ss";
            case 'ı' or 'İ': return "i";
            case 'ł': return "l";
            case 'đ' or 'ð': return "d";
            case 'œ': return "oe";
            case 'þ': return "th";
        }

        if (char.IsSurrogate(c))
        {
            return c.ToString();
        }

        var parts = c.ToString().Normalize(NormalizationForm.FormD);
        return parts.Length == 1 ? parts : parts[0].ToString();
    }
}
