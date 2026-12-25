using System.Collections.Frozen;
using System.Globalization;
using System.Text;

namespace Stifinder.Core.Windows;

/// <summary>
/// Recognizes a program whose name makes it look like a document: "Kontrakt.pdf.exe", or a name where an invisible
/// character turns the ending around on the screen. Opening such a file runs it, and the name is chosen so the user
/// will not notice. A search that puts the best match at the top makes that easier, not harder, so it asks first.
/// <para>
/// A program that calls itself a program is left alone. People run those on purpose, and Windows has its own warning
/// for the ones that came from the internet.
/// </para>
/// </summary>
internal static class DisguisedProgram
{
    /// <summary>Endings that Windows runs, or follows to something it runs, when the file is opened.</summary>
    private static readonly FrozenSet<string> Runs = Set(
        "exe com scr pif bat cmd vbs vbe js jse wsf wsh hta msi msp msix msixbundle appx appxbundle appinstaller lnk url scf cpl jar reg msc " +
        "chm application appref-ms settingcontent-ms library-ms searchconnector-ms diagcab");

    /// <summary>Endings people expect to be something to read, look at or listen to.</summary>
    private static readonly FrozenSet<string> Documents = Set(
        "pdf doc docx docm rtf odt txt md xls xlsx xlsm csv ods ppt pptx odp jpg jpeg png gif bmp webp heic tif tiff mp3 wav mp4 mov avi mkv zip htm html eml msg");

    public static bool Is(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var ending = name.LastIndexOf('.');
        if (ending <= 0 || !Runs.Contains(name[(ending + 1)..].Trim()))
        {
            return false;
        }

        var rest = name[..ending];
        if (rest.Any(IsInvisible))
        {
            return true;
        }

        // "kontrakt.pdf .exe": the spaces are there to push the real ending away from the one that is meant to be read.
        var before = rest.TrimEnd();
        var inner = before.LastIndexOf('.');
        return inner > 0 && Documents.Contains(before[(inner + 1)..]);
    }

    /// <summary>The name without the tricks: no characters that change the direction of the text, and no long rows of spaces.</summary>
    public static string PlainName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var plain = new StringBuilder(name.Length);
        foreach (var c in name.Where(c => !IsInvisible(c)))
        {
            if (c != ' ' || plain.Length == 0 || plain[^1] != ' ')
            {
                plain.Append(c);
            }
        }

        return plain.ToString();
    }

    /// <summary>Characters that take up no room but change how the rest is shown, such as "write from right to left from here".</summary>
    private static bool IsInvisible(char c) => CharUnicodeInfo.GetUnicodeCategory(c) is UnicodeCategory.Format or UnicodeCategory.Control;

    private static FrozenSet<string> Set(string endings) => endings.Split(' ').ToFrozenSet(StringComparer.OrdinalIgnoreCase);
}
