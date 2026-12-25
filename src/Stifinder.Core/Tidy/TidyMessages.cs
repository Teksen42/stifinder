using System.Globalization;
using Stifinder.Core.Windows;
using static Stifinder.Core.Text.Speech;

namespace Stifinder.Core.Tidy;

/// <summary>What the user is told.</summary>
internal static class TidyMessages
{
    public static string Gone => Say("Filen er der ikke længere.", "The file is no longer there.");

    public static string InTheBin => Say(
        "Ligger i papirkurven. Åbn papirkurven, højreklik på filen, og vælg Gendan.",
        "It is in the Recycle Bin. Open the Recycle Bin, right-click the file and choose Restore.");

    public static string MaybeInTheBin => Say(
        "Filen var på vej i papirkurven, da noget gik galt, og ingen så den komme frem. Kig efter den i papirkurven og i mappen.",
        "The file was on its way to the Recycle Bin when something went wrong, and nobody saw it arrive. Look for it in the Recycle Bin and in the folder.");

    public static string MaybeMoved(string folder) =>
        Say(
            $"Oprydningen stoppede midt i flytningen, så det er usikkert, hvor filen er. Kig efter den her i mappen og i {folder}. Den er ikke rørt.",
            $"The tidy-up stopped in the middle of the move, so it is uncertain where the file is. Look for it in this folder and in {folder}. It has not been touched.");

    /// <summary>Said by the undo, which can be tried again.</summary>
    public static string Missing(string folder, bool folderIsThere) => folderIsThere
        ? Say(
            $"Filen ligger ikke længere i {folder}, så den kunne ikke lægges tilbage. Er den bare flyttet, så læg den tilbage, og fortryd igen.",
            $"The file is no longer in {folder}, so it could not be put back. If it has only been moved, put it there again and undo once more.")
        : Say(
            $"Mappen {folder} er væk eller har fået et andet navn, så filen kunne ikke lægges tilbage. Giv mappen sit navn igen, og fortryd igen.",
            $"The folder {folder} is gone or has another name, so the file could not be put back. Give the folder its name again and undo once more.");

    public static string Files(int count) => count == 1 ? Say("1 fil", "1 file") : count.ToString("N0", Culture) + Say(" filer", " files");

    public static string Folders(int count) => count == 1 ? Say("1 mappe", "1 folder") : count.ToString("N0", Culture) + Say(" mapper", " folders");

    public static string Date(DateOnly date) => date.ToString(Say("d. MMMM yyyy", "d MMMM yyyy"), Culture);

    /// <summary>
    /// The reason in words the user can do something with. <paramref name="otherwise"/> covers what nobody has words for.
    /// </summary>
    public static string Explain(Exception exception, string path, string otherwise) => (exception, WindowsError(exception)) switch
    {
        (FileNotFoundException, _) => Gone,
        (DirectoryNotFoundException, _) => Say("Mappen er der ikke længere.", "The folder is no longer there."),
        (PathTooLongException, _) or (IOException, 206) => Say(
            "Navnet på filen og mapperne bliver for langt til Windows.",
            "The name of the file and its folders becomes too long for Windows."),
        (UnauthorizedAccessException, _) or (IOException, 5) => Say(
            "Windows giver ikke lov til at røre filen. Den er beskyttet eller åben i et andet program.",
            "Windows does not allow the file to be touched. It is protected or open in another program."),
        (IOException, 32 or 33) => Say("Filen er åben i et andet program. Luk den, og prøv igen.", "The file is open in another program. Close it and try again."),
        (IOException, 39 or 112) => Say("Der er ikke plads på drevet.", "There is no room on the drive."),
        (IOException, >= 358 and <= 404) => Say(
            "Filen ligger kun i OneDrive, og OneDrive svarer ikke. Start OneDrive, og prøv igen.",
            "The file is only in OneDrive, and OneDrive does not answer. Start OneDrive and try again."),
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
