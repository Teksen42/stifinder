using System.Text.RegularExpressions;

namespace Stifinder.Core.Search;

/// <summary>Takes anything that looks like a CPR number out of what is sent to Claude. It would rather take too much than too little.</summary>
internal static partial class CprGuard
{
    public static string Remove(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Number().IsMatch(text) ? Spaces().Replace(Number().Replace(text, " "), " ").Trim() : text;
    }

    // Day, month, year with or without the century, and four digits, with any of the usual signs between.
    [GeneratedRegex(@"(?<!\d)(?:0[1-9]|[1-9]\d)[ ./]?-?\d{2}[ ./]?-?(?:\d{2}|(?:19|20)\d{2})[ ./]?[-–—]?[ ]?\d{4}(?!\d)", RegexOptions.CultureInvariant)]
    private static partial Regex Number();

    [GeneratedRegex(@"\s{2,}", RegexOptions.CultureInvariant)]
    private static partial Regex Spaces();
}
