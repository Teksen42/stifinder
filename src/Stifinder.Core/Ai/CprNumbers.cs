using System.Text.RegularExpressions;

namespace Stifinder.Core.Ai;

/// <summary>
/// The last check before something is sent to Claude. Six digits and four digits with nothing but a separator between
/// them count as a CPR number. That also catches some order numbers and times, which costs nothing but a little help.
/// </summary>
internal static partial class CprNumbers
{
    public const string Hidden = "[skjult]";

    public static bool In(string text) => Pattern().IsMatch(text);

    public static string Mask(string text) => Pattern().Replace(text, Hidden);

    // Digits around the number go too, so "19000000-0000" leaves nothing behind.
    [GeneratedRegex(@"\d*\d{6}[-–_. ]{0,3}\d{4}\d*")]
    private static partial Regex Pattern();
}
