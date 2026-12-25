using static Stifinder.Core.Text.Speech;

namespace Stifinder.Core.Windows;

/// <summary>The rules Windows has for names, with a reason when a name breaks one.</summary>
internal static class FileNames
{
    private static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "COM¹", "COM²", "COM³",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9", "LPT¹", "LPT²", "LPT³",
    };

    /// <summary>Returns the name as Windows will store it, or throws with the reason it cannot.</summary>
    public static string Check(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (name.AsSpan().IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            throw new IOException(Say("Et navn må ikke indeholde \\ / : * ? \" < > | eller usynlige tegn.", "A name cannot contain \\ / : * ? \" < > | or invisible characters."));
        }

        // Windows drops dots and spaces at the end without a word, and the file would get another name than shown.
        var clean = name.TrimStart().TrimEnd(' ', '.');
        if (clean.Length == 0)
        {
            throw new IOException(Say("Skriv et navn.", "Type a name."));
        }

        if (clean.Length > 255)
        {
            throw new IOException(Say("Navnet er for langt. Det må højst fylde 255 tegn.", "The name is too long. It can have at most 255 characters."));
        }

        // NUL.txt is as reserved as NUL.
        var stem = clean.Split('.')[0].TrimEnd();
        return Reserved.Contains(stem)
            ? throw new IOException(Say($"\"{stem}\" er et navn, Windows bruger selv. Vælg et andet.", $"\"{stem}\" is a name Windows uses itself. Choose another one."))
            : clean;
    }
}
