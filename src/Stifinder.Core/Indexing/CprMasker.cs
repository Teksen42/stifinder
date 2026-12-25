using System.Globalization;
using System.Text;

namespace Stifinder.Core.Indexing;

/// <summary>
/// Replaces Danish personal numbers (CPR) with "[CPR]" before a text is stored, shown or sent.
/// <para>
/// PDFs and text recognition tear numbers apart, so this reads ten digits together with whatever stands between
/// them and judges the shape, instead of looking for one spelling. When in doubt it masks: a hidden order number
/// is a nuisance, a leaked personal number is not allowed to happen.
/// </para>
/// <para>This is the only place in the program that knows what such a number looks like.</para>
/// </summary>
public static class CprMasker
{
    public const string Replacement = "[CPR]";

    private const int Digits = 10;
    private const int Split = 6; // the gap between date and serial number
    private const int Century = 2; // the digits a year has more when it is written in full
    private const int LongestGap = 12;
    private const int LongestInnerSpace = 3;
    private const int KeywordDistance = 24;
    private const char SoftHyphen = '\u00AD';

    private enum GapKind
    {
        None,
        Space,
        LineBreak,
        Dash,
        Dot,
        Other,
    }

    /// <summary>What stands between two digits.</summary>
    private readonly record struct Gap(GapKind Kind, int Length, bool HasDash, bool BreakBeforeDash)
    {
        public bool IsNone => Kind == GapKind.None;

        public bool IsNoneOrSpace => Kind == GapKind.None || (Kind == GapKind.Space && Length <= LongestInnerSpace);
    }

    public static string Mask(string text) => Mask(text, strict: false);

    /// <summary>
    /// The text as it may leave the computer: masked, and without invisible characters, since a number they pull apart
    /// would be whole again at the other end. It is stricter than <see cref="Mask(string)"/>. A date and four digits,
    /// such as "01-02-2024 1500", are most often a day and an amount. The index needs those, but nobody else does.
    /// </summary>
    public static string MaskForSending(string text) =>
        // Twice, because a soft hyphen can be the hyphen in the number or something nobody sees.
        Mask(WithoutInvisible(Mask(text, strict: true)), strict: true);

    /// <summary>True when there is a personal number in the text, in the strict reading.</summary>
    public static bool IsIn(string text) => MaskForSending(text).Contains(Replacement, StringComparison.Ordinal);

    private static string Mask(string text, bool strict)
    {
        ArgumentNullException.ThrowIfNull(text);
        StringBuilder? result = null;
        var copied = 0;
        var i = 0;
        while (i < text.Length)
        {
            if (Value(text[i]) < 0 && !IsLookalike(text[i]))
            {
                i++;
                continue;
            }

            var length = Match(text, i, strict);
            if (length == 0)
            {
                i++;
                continue;
            }

            result ??= new StringBuilder(text.Length);
            result.Append(text, copied, i - copied).Append(Replacement);
            i += length;
            copied = i;
        }

        return result is null ? text : result.Append(text, copied, text.Length - copied).ToString();
    }

    /// <summary>
    /// Excel stores a personal number typed as a number without its leading zero. Puts it back, so the number is recognized.
    /// </summary>
    internal static string RestoreLeadingZero(string cell)
    {
        if (cell.Length != Digits - 1 || !cell.All(char.IsAsciiDigit))
        {
            return cell;
        }

        var padded = "0" + cell;
        return IsDate([.. padded.Take(Split).Select(c => c - '0')]) ? padded : cell;
    }

    /// <summary>The length of the personal number that begins at <paramref name="start"/>, or 0.</summary>
    private static int Match(string text, int start, bool strict)
    {
        Span<int> digits = stackalloc int[Digits];
        Span<Gap> gaps = stackalloc Gap[Digits];

        if (start > 0 && Value(text[start - 1]) >= 0)
        {
            return MatchGlued(text, start, digits, gaps);
        }

        if (Value(text[start]) < 0 || !Read(text, start, digits, gaps, out var end))
        {
            var lookalike = MatchLookalike(text, start);
            return lookalike > 0 || Value(text[start]) < 0 ? lookalike : MatchNineAfterKeyword(text, start);
        }

        return IsPersonalNumber(text, start, end, digits, gaps, strict) ? end - start : MatchWithCentury(text, start, strict);
    }

    private static bool IsPersonalNumber(string text, int start, int end, ReadOnlySpan<int> digits, ReadOnlySpan<Gap> gaps, bool strict)
    {
        var date = IsDate(digits);
        var split = gaps[Split];
        var digitFollows = end < text.Length && Value(text[end]) >= 0;
        var whole = true; // no gaps inside the six and the four
        var spaced = true; // nothing but spaces inside the six and the four
        var separate = true; // a gap after every digit
        var boxes = true; // each digit on its own, as in a form with a box for each
        for (var i = 1; i < Digits; i++)
        {
            boxes &= gaps[i].Kind is GapKind.Space or GapKind.LineBreak && gaps[i].Length <= LongestInnerSpace;
            if (i != Split)
            {
                whole &= gaps[i].IsNone;
                spaced &= gaps[i].IsNoneOrSpace;
                separate &= !gaps[i].IsNone;
            }
        }

        if (whole)
        {
            if (date)
            {
                // With a dash it is a personal number even when the next column is glued on. Without one, more digits make it another number.
                return split.HasDash || !digitFollows;
            }

            if (split.Kind == GapKind.Dash && !split.BreakBeforeDash && !digitFollows)
            {
                return true;
            }
        }

        if (spaced && split.Kind == GapKind.Dash && (date || separate))
        {
            return true;
        }

        if (date && IsDotted(gaps) && !digitFollows && (split.Kind == GapKind.Dash || (strict && split.Kind is GapKind.Space or GapKind.LineBreak or GapKind.Dot)))
        {
            return true;
        }

        if (date && boxes && !IsConnected(text, start, end, acrossLines: true))
        {
            return true;
        }

        if (date && spaced && !digitFollows)
        {
            var datePairs = !gaps[2].IsNone && !gaps[4].IsNone && !split.IsNone &&
                gaps[1].IsNone && gaps[3].IsNone && gaps[5].IsNone && gaps[7].IsNone && gaps[8].IsNone && gaps[9].IsNone;
            if (datePairs)
            {
                return true; // 01 02 03 1234
            }

            if (split.IsNoneOrSpace && !IsConnected(text, start, end) && !IsAmount(gaps) && !IsPhoneAndMore(gaps))
            {
                return true;
            }
        }

        return IsAfterKeyword(text, start) && IsLoose(gaps) && !digitFollows && (date || !IsConnected(text, start, end));
    }

    /// <summary>01-02-2003-1234 or 010220031234. With a space or a dot before the last four it takes the strict reading.</summary>
    private static int MatchWithCentury(string text, int start, bool strict)
    {
        const int CenturySplit = Split + Century;
        Span<int> digits = stackalloc int[Digits + Century];
        Span<Gap> gaps = stackalloc Gap[Digits + Century];
        if (!Read(text, start, digits, gaps, out var end, CenturySplit) ||
            !IsDate(digits) ||
            ((digits[4] * 10) + digits[5]) is not (18 or 19 or 20) ||
            (end < text.Length && Value(text[end]) >= 0)) // 01-02-2024-123456 is a day and a time.
        {
            return 0;
        }

        for (var i = 1; i < gaps.Length; i++)
        {
            if (i is not (2 or 4 or CenturySplit) && !gaps[i].IsNone)
            {
                return 0;
            }
        }

        var split = gaps[CenturySplit];
        var isWritten = gaps[2].Kind == gaps[4].Kind && gaps[2].Kind is not (GapKind.Other or GapKind.LineBreak) && gaps[2].Length <= LongestInnerSpace;
        var belongs = split.IsNone || (split.Kind == GapKind.Dash && split.Length == 1) || (strict && split.Kind != GapKind.Other);
        return isWritten && belongs ? end - start : 0;
    }

    /// <summary>
    /// 1010203-1234: a page number or another column has been glued to the front. Only with a dash, since a long run of digits is
    /// something else. 20240102-1234 is a date and a time.
    /// </summary>
    private static int MatchGlued(string text, int start, Span<int> digits, Span<Gap> gaps)
    {
        // Cheap test first: the dash has to follow right after six digits.
        if (start + Split >= text.Length || Value(text[start + Split]) >= 0 || !Read(text, start, digits, gaps, out var end))
        {
            return 0;
        }

        for (var i = 1; i < Digits; i++)
        {
            if (i != Split && !gaps[i].IsNone)
            {
                return 0;
            }
        }

        return gaps[Split].Kind == GapKind.Dash && IsDate(digits) && !IsTimestamp(text, start, digits) ? end - start : 0;
    }

    private static bool IsTimestamp(string text, int start, ReadOnlySpan<int> digits)
    {
        if (start < 2 || (start > 2 && Value(text[start - 3]) >= 0))
        {
            return false;
        }

        var century = (Value(text[start - 2]) * 10) + Value(text[start - 1]);
        var month = (digits[2] * 10) + digits[3];
        var day = (digits[4] * 10) + digits[5];
        var hour = (digits[6] * 10) + digits[7];
        var minute = (digits[8] * 10) + digits[9];
        return century is 19 or 20 && month is >= 1 and <= 12 && day is >= 1 and <= 31 && hour < 24 && minute < 60;
    }

    /// <summary>Text recognition reads 0 as O and 1 as l. Only with a dash and mostly real digits.</summary>
    private static int MatchLookalike(string text, int start)
    {
        if (start > 0 && char.IsLetterOrDigit(text[start - 1]))
        {
            return 0;
        }

        Span<int> digits = stackalloc int[Digits];
        var real = 0;
        var position = start;
        for (var i = 0; i < Digits; i++)
        {
            if (i == Split)
            {
                var gap = ReadGap(text, ref position, isSplit: true);
                if (gap.Kind != GapKind.Dash)
                {
                    return 0;
                }
            }

            if (position >= text.Length)
            {
                return 0;
            }

            var value = Value(text[position]);
            real += value >= 0 ? 1 : 0;
            digits[i] = value >= 0 ? value : LookalikeValue(text[position]);
            if (digits[i] < 0)
            {
                return 0;
            }

            position++;
        }

        var ends = position >= text.Length || !char.IsLetterOrDigit(text[position]);
        return ends && real >= 6 && IsDate(digits) ? position - start : 0;
    }

    /// <summary>"CPR 10203-1234": the leading zero is gone. Only right after the word CPR.</summary>
    private static int MatchNineAfterKeyword(string text, int start)
    {
        Span<int> digits = stackalloc int[Digits];
        digits[0] = 0;
        var position = start;
        for (var i = 1; i < Digits; i++)
        {
            if (i == Split && ReadGap(text, ref position, isSplit: true).Kind is not (GapKind.Dash or GapKind.None or GapKind.Space))
            {
                return 0;
            }

            if (position >= text.Length || (digits[i] = Value(text[position])) < 0)
            {
                return 0;
            }

            position++;
        }

        var ends = position >= text.Length || Value(text[position]) < 0;
        return ends && IsDate(digits) && IsAfterKeyword(text, start) ? position - start : 0;
    }

    /// <summary>As many digits as there is room for from <paramref name="start"/>, and the gaps before each of them.</summary>
    private static bool Read(string text, int start, Span<int> digits, Span<Gap> gaps, out int end, int split = Split)
    {
        end = start;
        for (var i = 0; i < digits.Length; i++)
        {
            gaps[i] = i == 0 ? default : ReadGap(text, ref end, i == split);
            if (end >= text.Length)
            {
                return false;
            }

            digits[i] = Value(text[end]);
            if (digits[i] < 0)
            {
                return false;
            }

            end++;
        }

        return true;
    }

    /// <param name="isSplit">Between the date and the serial number a soft hyphen is the hyphen. Elsewhere it cannot be seen.</param>
    private static Gap ReadGap(string text, ref int position, bool isSplit)
    {
        var length = 0;
        int spaces = 0, dashes = 0, dots = 0, others = 0;
        var lineBreak = false;
        var breakBeforeDash = false;
        for (; position < text.Length; position++)
        {
            var c = text[position];
            if (char.IsLetterOrDigit(c))
            {
                break;
            }

            if (IsInvisible(c) || (c == SoftHyphen && !isSplit))
            {
                continue;
            }

            if (++length > LongestGap)
            {
                break; // the caller finds no digit here and gives up
            }

            if (IsDash(c))
            {
                breakBeforeDash |= lineBreak && dashes == 0;
                dashes++;
            }
            else if (c is '\n' or '\r' or '\v' or '\f' or '\u0085' or '\u2028' or '\u2029')
            {
                lineBreak = true;
            }
            else if (char.IsWhiteSpace(c) || char.IsControl(c) || c == '_') // File names use _ for a space.
            {
                spaces++;
            }
            else if (c is '.' or '/')
            {
                dots++;
            }
            else
            {
                others++;
            }
        }

        var kind =
            others > 0 || (dots > 0 && dashes > 0) || dots > 1 ? GapKind.Other
            : dots == 1 ? GapKind.Dot
            : dashes > 0 ? GapKind.Dash
            : lineBreak ? GapKind.LineBreak
            : spaces > 0 ? GapKind.Space
            : GapKind.None;
        return new Gap(kind, length, dashes > 0, breakBeforeDash);
    }

    /// <summary>01.02.03, 01/02/03 or 01-02-03.</summary>
    private static bool IsDotted(ReadOnlySpan<Gap> gaps) =>
        gaps[2].Kind is GapKind.Dot or GapKind.Dash && gaps[2].Length == 1 && gaps[4] == gaps[2] &&
        gaps[1].IsNone && gaps[3].IsNone && gaps[5].IsNone && gaps[7].IsNone && gaps[8].IsNone && gaps[9].IsNone;

    /// <summary>1 012 031 234</summary>
    private static bool IsAmount(ReadOnlySpan<Gap> gaps) =>
        !gaps[1].IsNone && !gaps[4].IsNone && !gaps[7].IsNone &&
        gaps[2].IsNone && gaps[3].IsNone && gaps[5].IsNone && gaps[6].IsNone && gaps[8].IsNone && gaps[9].IsNone;

    /// <summary>20121085 12: a phone number and the number after it.</summary>
    private static bool IsPhoneAndMore(ReadOnlySpan<Gap> gaps)
    {
        for (var i = 1; i < 8; i++)
        {
            if (!gaps[i].IsNone)
            {
                return false;
            }
        }

        return !gaps[8].IsNone;
    }

    /// <summary>After the word CPR any short separator will do, but no line breaks inside the six and the four.</summary>
    private static bool IsLoose(ReadOnlySpan<Gap> gaps)
    {
        for (var i = 1; i < Digits; i++)
        {
            if (gaps[i].Length > LongestInnerSpace || (i != Split && gaps[i].Kind == GapKind.LineBreak))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>True when more digits stand right next to these on the same line, as in two phone numbers in a row.</summary>
    private static bool IsConnected(string text, int start, int end, bool acrossLines = false)
    {
        var before = start - 1;
        while (before >= 0 && start - before <= LongestInnerSpace && IsSpace(text[before], acrossLines))
        {
            before--;
        }

        if (before >= 0 && Value(text[before]) >= 0)
        {
            return true;
        }

        var after = end;
        while (after < text.Length && after - end < LongestInnerSpace && IsSpace(text[after], acrossLines))
        {
            after++;
        }

        return after < text.Length && Value(text[after]) >= 0;
    }

    private static bool IsAfterKeyword(string text, int start)
    {
        var from = start;
        while (from > 0 && start - from < KeywordDistance && Value(text[from - 1]) < 0)
        {
            from--;
        }

        // What this class has written itself is not the word CPR.
        var before = text.AsSpan(from, start - from);
        var written = before.LastIndexOf(Replacement, StringComparison.Ordinal);
        if (written >= 0)
        {
            before = before[(written + Replacement.Length)..];
        }

        return before.Contains("cpr", StringComparison.OrdinalIgnoreCase) ||
            before.Contains("personnummer", StringComparison.OrdinalIgnoreCase) ||
            before.Contains("personnr", StringComparison.OrdinalIgnoreCase) ||
            before.Contains("person-nr", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>DDMMYY, where 60 may have been added to the day (replacement numbers).</summary>
    private static bool IsDate(ReadOnlySpan<int> digits)
    {
        var day = (digits[0] * 10) + digits[1];
        var month = (digits[2] * 10) + digits[3];
        if (day > 60)
        {
            day -= 60;
        }

        return month is >= 1 and <= 12 && day >= 1 && day <= DateTime.DaysInMonth(2000, month);
    }

    private static int Value(char c)
    {
        if (c is >= '0' and <= '9')
        {
            return c - '0';
        }

        return c > 127 && char.IsDigit(c) ? CharUnicodeInfo.GetDecimalDigitValue(c) : -1;
    }

    private static bool IsLookalike(char c) => LookalikeValue(c) >= 0;

    private static int LookalikeValue(char c) => c switch
    {
        'O' or 'o' => 0,
        'l' or 'I' => 1,
        _ => -1,
    };

    private static bool IsSpace(char c, bool alsoLineBreaks) => (alsoLineBreaks || c is not ('\n' or '\r')) && (char.IsWhiteSpace(c) || c == '_' || IsInvisible(c));

    /// <summary>Joiners, marks for the reading direction and the like. The soft hyphen is one too, but it can also be the hyphen in the number.</summary>
    private static bool IsInvisible(char c) => c > 127 && c != SoftHyphen && CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.Format;

    private static string WithoutInvisible(string text) =>
        text.Any(c => c == SoftHyphen || IsInvisible(c)) ? string.Concat(text.Where(c => c != SoftHyphen && !IsInvisible(c))) : text;

    /// <summary>A soft hyphen counts, because PDFs often use it for a visible one.</summary>
    private static bool IsDash(char c) =>
        c is '-' or SoftHyphen or '\u2043' or '\u2212' or '~' or '\u2053' || CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.DashPunctuation;
}
