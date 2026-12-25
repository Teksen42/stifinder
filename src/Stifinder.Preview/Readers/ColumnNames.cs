namespace Stifinder.Preview.Readers;

internal static class ColumnNames
{
    /// <summary>0 is A, 25 is Z and 26 is AA.</summary>
    public static string Of(int index)
    {
        var name = "";
        for (var rest = index + 1; rest > 0; rest = (rest - 1) / 26)
        {
            name = (char)('A' + ((rest - 1) % 26)) + name;
        }

        return name;
    }

    /// <summary>The column of a cell reference such as "AB12", or -1.</summary>
    public static int IndexOf(string? reference)
    {
        var index = 0;
        foreach (var letter in reference ?? "")
        {
            if (!char.IsAsciiLetterUpper(letter) || index > 20_000)
            {
                break;
            }

            index = (index * 26) + (letter - 'A' + 1);
        }

        return index - 1;
    }
}

internal static class NumberText
{
    /// <summary>True for "12", "-5.250,50", "3,5 %" and "250 kr.", so numbers can stand to the right.</summary>
    public static bool IsNumber(string text)
    {
        var body = text.AsSpan().Trim();
        foreach (var unit in (ReadOnlySpan<string>)["%", "kr.", "kr", "DKK", "€", "$"])
        {
            if (body.EndsWith(unit, StringComparison.OrdinalIgnoreCase))
            {
                body = body[..^unit.Length].TrimEnd();
                break;
            }
        }

        var digits = 0;
        for (var i = 0; i < body.Length; i++)
        {
            if (char.IsAsciiDigit(body[i]))
            {
                digits++;
            }
            else if (!(body[i] is '.' or ',' or ' ' or '\u00a0' || (i == 0 && body[i] is '-' or '+' or '−')))
            {
                return false;
            }
        }

        return digits > 0;
    }
}
