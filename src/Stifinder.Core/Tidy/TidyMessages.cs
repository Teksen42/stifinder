using System.Globalization;
using Stifinder.Core.Windows;

namespace Stifinder.Core.Tidy;

/// <summary>What the user is told, in Danish.</summary>
internal static class TidyMessages
{
    public const string Gone = "Filen er der ikke længere.";

    public const string InTheBin = "Ligger i papirkurven. Åbn papirkurven, højreklik på filen, og vælg Gendan.";

    public const string MaybeInTheBin = "Filen var på vej i papirkurven, da noget gik galt, og ingen så den komme frem. Kig efter den i papirkurven og i mappen.";

    private static readonly CultureInfo Danish = CultureInfo.GetCultureInfo("da-DK");

    public static string MaybeMoved(string folder) =>
        $"Oprydningen stoppede midt i flytningen, så det er usikkert, hvor filen er. Kig efter den her i mappen og i {folder}. Den er ikke rørt.";

    /// <summary>Said by the undo, which can be tried again.</summary>
    public static string Missing(string folder, bool folderIsThere) => folderIsThere
        ? $"Filen ligger ikke længere i {folder}, så den kunne ikke lægges tilbage. Er den bare flyttet, så læg den tilbage, og fortryd igen."
        : $"Mappen {folder} er væk eller har fået et andet navn, så filen kunne ikke lægges tilbage. Giv mappen sit navn igen, og fortryd igen.";

    public static string Files(int count) => count == 1 ? "1 fil" : string.Create(Danish, $"{count:N0} filer");

    public static string Folders(int count) => count == 1 ? "1 mappe" : string.Create(Danish, $"{count:N0} mapper");

    public static string Date(DateOnly date) => date.ToString("d. MMMM yyyy", Danish);

    /// <summary>
    /// The reason in words the user can do something with. <paramref name="otherwise"/> covers what nobody has words for.
    /// </summary>
    public static string Explain(Exception exception, string path, string otherwise) => (exception, WindowsError(exception)) switch
    {
        (FileNotFoundException, _) => Gone,
        (DirectoryNotFoundException, _) => "Mappen er der ikke længere.",
        (PathTooLongException, _) or (IOException, 206) => "Navnet på filen og mapperne bliver for langt til Windows.",
        (UnauthorizedAccessException, _) or (IOException, 5) => "Windows giver ikke lov til at røre filen. Den er beskyttet eller åben i et andet program.",
        (IOException, 32 or 33) => "Filen er åben i et andet program. Luk den, og prøv igen.",
        (IOException, 39 or 112) => "Der er ikke plads på drevet.",
        (IOException, >= 358 and <= 404) => "Filen ligger kun i OneDrive, og OneDrive svarer ikke. Start OneDrive, og prøv igen.",
        (IOException, 0) when IsWrittenForTheUser(exception) => exception.Message,
        (IOException, _) => FileErrors.Known(exception.HResult, path)?.Message ?? otherwise,
        _ => otherwise,
    };

    /// <summary>The last digits are only a Windows error when the first ones say so. In 0x80270020 they mean something else than in 0x80070020.</summary>
    private static int WindowsError(Exception exception) => (uint)exception.HResult >> 16 == 0x8007 ? exception.HResult & 0xFFFF : 0;

    /// <summary>
    /// True for a refusal from <see cref="Model.IDesktopFiles"/>, such as a full bin. It has no code and nothing behind it,
    /// where Windows' own text always has one of them. A text with a path in it is not shown even then.
    /// </summary>
    private static bool IsWrittenForTheUser(Exception exception) =>
        exception.HResult == new IOException().HResult && exception.InnerException is null && !exception.Message.Contains('\\');
}
