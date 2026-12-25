using System.Globalization;

namespace Stifinder.Core.Tidy;

/// <summary>What the user is told, in Danish.</summary>
internal static class TidyMessages
{
    public const string InTheBin = "Ligger i Papirkurven. Åbn Papirkurven, højreklik på filen og vælg Gendan.";

    private static readonly CultureInfo Danish = CultureInfo.GetCultureInfo("da-DK");

    public static string Files(int count) => count == 1 ? "1 fil" : string.Create(Danish, $"{count:N0} filer");

    public static string Folders(int count) => count == 1 ? "1 mappe" : string.Create(Danish, $"{count:N0} mapper");

    public static string Date(DateOnly date) => date.ToString("d. MMMM yyyy", Danish);

    /// <summary>Windows' own reason in words the user can do something with. <paramref name="otherwise"/> covers the rest.</summary>
    public static string Explain(Exception exception, string otherwise) => (exception, exception.HResult & 0xFFFF) switch
    {
        (FileNotFoundException, _) => "Filen er der ikke længere.",
        (DirectoryNotFoundException, _) => "Mappen er der ikke længere.",
        (PathTooLongException, _) or (IOException, 206) => "Navnet på filen og mapperne bliver for langt til Windows.",
        (UnauthorizedAccessException, _) => "Windows giver ikke lov til at røre filen.",
        (IOException, 32 or 33) => "Filen er åben i et andet program. Luk den og prøv igen.",
        (IOException, 39 or 112) => "Der er ikke plads på disken.",
        (IOException, >= 358 and <= 404) => "Filen ligger kun i OneDrive, og OneDrive svarer ikke. Start OneDrive og prøv igen.",
        _ => otherwise,
    };
}
