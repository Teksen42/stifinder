using System.Globalization;

namespace Stifinder.Core.Text;

/// <summary>
/// The language the program speaks. Both texts stand side by side where they are used, so none of them can be forgotten.
/// It is chosen once, before anything is shown, and a new choice takes a new start. A text must therefore not be kept in
/// something static, which may be made before the choice.
/// </summary>
public static class Speech
{
    public const string Danish = "da";
    public const string English = "en";

    private static readonly CultureInfo InDanish = CultureInfo.GetCultureInfo("da-DK");
    private static readonly CultureInfo InEnglish = CultureInfo.GetCultureInfo("en-GB");
    private static volatile bool _isEnglish;

    public static string Language => _isEnglish ? English : Danish;

    /// <summary>How numbers and dates are written.</summary>
    public static CultureInfo Culture => _isEnglish ? InEnglish : InDanish;

    /// <summary>Anything but English is Danish, which the program was made in.</summary>
    public static void Use(string? language) => _isEnglish = language == English;

    public static string Say(string danish, string english) => _isEnglish ? english : danish;

    /// <summary>In a language that has been chosen but is not in use yet.</summary>
    public static string Say(string danish, string english, string language) => language == English ? english : danish;
}
