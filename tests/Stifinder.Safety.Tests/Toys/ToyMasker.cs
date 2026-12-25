using System.Globalization;
using System.Text;

namespace Stifinder.Safety.Tests.Toys;

/// <summary>
/// The tests' own reading of the rule, written without looking at the program's. Finds ten digits that can be a CPR
/// number by looking at what stands between them, rather than with a regular expression.
/// </summary>
internal static class ToyMasker
{
    private const string Mark = "[CPR]";
    private const string Dashes = "-\u2010\u2011\u2012\u2013\u2014\u2212\uFF0D\uFE63";

    private enum Gap
    {
        None,
        Space,
        Dash,
        Dot,
        Slash,
        Other,
    }

    private readonly record struct Digit(int Start, int End, int Value);

    public static string Mask(string text)
    {
        var digits = Find(text);
        var result = new StringBuilder(text.Length);
        var copied = 0;
        for (var i = 0; i < digits.Count;)
        {
            var length = Length(text, digits, i);
            if (length == 0)
            {
                i++;
                continue;
            }

            result.Append(text, copied, digits[i].Start - copied).Append(Mark);
            copied = digits[i + length - 1].End;
            i += length;
        }

        return result.Append(text, copied, text.Length - copied).ToString();
    }

    /// <summary>How many digits the number that begins here has, or 0 when none does.</summary>
    private static int Length(string text, List<Digit> digits, int first)
    {
        if (first > 0 && digits[first - 1].End == digits[first].Start)
        {
            return 0;
        }

        return Fits(12) && FullYear() ? 12 : Fits(10) && Usual() ? 10 : 0;

        bool Fits(int count) =>
            first + count <= digits.Count && (first + count == digits.Count || digits[first + count].Start > digits[first + count - 1].End);

        bool FullYear() =>
            IsDate() && Number(4, 2) is >= 18 and <= 20 && Between(7) == Gap.Dash && Enumerable.Range(0, 11).All(i => i == 7 || Between(i) == Gap.None);

        bool Usual()
        {
            if (!IsDate())
            {
                return false;
            }

            var middle = Between(5);
            var others = Enumerable.Range(0, 9).Where(i => i != 5).Select(Between).ToList();
            if (others.All(gap => gap == Gap.None))
            {
                return middle is Gap.None or Gap.Space or Gap.Dash;
            }

            var dateOnly = others[0] == Gap.None && others[2] == Gap.None && others.Skip(4).All(gap => gap == Gap.None) && others[1] == others[3];
            if (dateOnly && others[1] is Gap.Dot or Gap.Slash)
            {
                return middle == Gap.Dash;
            }

            // Pulled apart by spaces. Then it must not be a piece of a longer row of numbers, such as two phone numbers.
            if (!others.All(gap => gap is Gap.None or Gap.Space) || HasNeighbour())
            {
                return false;
            }

            var spaced = others.All(gap => gap == Gap.Space);
            return middle == Gap.Dash || (middle == Gap.Space && (spaced || (dateOnly && others[1] == Gap.Space)));
        }

        bool HasNeighbour() =>
            (first > 0 && IsNextTo(first - 1, first)) || (first + 10 < digits.Count && IsNextTo(first + 9, first + 10));

        bool IsNextTo(int left, int right) => digits[right].Start - digits[left].End == 1 && text[digits[left].End] is ' ' or '\u00A0';

        bool IsDate() => Number(0, 2) is (>= 1 and <= 31) or (>= 61 and <= 91) && Number(2, 2) is >= 1 and <= 12;

        int Number(int offset, int count)
        {
            var number = 0;
            for (var i = 0; i < count; i++)
            {
                number = (number * 10) + digits[first + offset + i].Value;
            }

            return number;
        }

        Gap Between(int index) => Kind(text.AsSpan(digits[first + index].End..digits[first + index + 1].Start));
    }

    private static Gap Kind(ReadOnlySpan<char> between)
    {
        var kind = Gap.None;
        if (between.Length > 12)
        {
            return Gap.Other;
        }

        foreach (var c in between)
        {
            var next = c switch
            {
                '\u00AD' or '\uFFFD' => Gap.Dash,
                '.' => Gap.Dot,
                '/' => Gap.Slash,
                _ when Dashes.Contains(c, StringComparison.Ordinal) => Gap.Dash,
                _ when char.IsWhiteSpace(c) => Gap.Space,
                _ when char.GetUnicodeCategory(c) == UnicodeCategory.Format => Gap.None,
                _ => Gap.Other,
            };
            kind = (kind, next) switch
            {
                (_, Gap.None) => kind,
                (Gap.None, _) => next,
                (Gap.Space or Gap.Dash, Gap.Space or Gap.Dash) => (Gap)Math.Max((int)kind, (int)next),
                _ => Gap.Other,
            };
        }

        return kind;
    }

    private static List<Digit> Find(string text)
    {
        var digits = new List<Digit>();
        for (var i = 0; i < text.Length;)
        {
            var size = char.IsSurrogatePair(text, i) ? 2 : 1;
            var value = CharUnicodeInfo.GetDecimalDigitValue(text, i);
            if (value >= 0)
            {
                digits.Add(new Digit(i, i + size, value));
            }

            i += size;
        }

        return digits;
    }
}
