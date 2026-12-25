using System.Globalization;
using System.Text;

namespace Stifinder.Cli;

/// <summary>Numbers, dates and text the way a Dane reads them, whatever language Windows is set to.</summary>
internal static class Danish
{
    public static CultureInfo Culture { get; } = CultureInfo.GetCultureInfo("da-DK");

    public static string Count(long number) => number.ToString("N0", Culture);

    public static string Count(long number, string one, string many) => $"{Count(number)} {(number == 1 ? one : many)}";

    public static string Date(DateTime utc) => utc.ToLocalTime().ToString("dd-MM-yyyy", Culture);

    public static string Time(DateTime utc) => utc.ToLocalTime().ToString("dd-MM-yyyy HH:mm", Culture);

    public static string Size(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} byte",
        < 1024 * 1024 => string.Create(Culture, $"{bytes / 1024.0:N0} KB"),
        < 1024L * 1024 * 1024 => string.Create(Culture, $"{bytes / 1024.0 / 1024:N1} MB"),
        _ => string.Create(Culture, $"{bytes / 1024.0 / 1024 / 1024:N1} GB"),
    };

    public static string Duration(TimeSpan time) => time.TotalSeconds < 60
        ? string.Create(Culture, $"{time.TotalSeconds:N1} sek.")
        : $"{(int)time.TotalMinutes} min. {time.Seconds} sek.";

    /// <summary>One line, without the control characters a text can use to steer the console.</summary>
    public static string OneLine(string text)
    {
        var result = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            if (char.IsWhiteSpace(c))
            {
                if (result.Length > 0 && result[^1] != ' ')
                {
                    result.Append(' ');
                }
            }
            else if (!char.IsControl(c))
            {
                result.Append(c);
            }
        }

        return result.ToString().TrimEnd();
    }
}
