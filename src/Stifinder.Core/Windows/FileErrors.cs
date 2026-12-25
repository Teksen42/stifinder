namespace Stifinder.Core.Windows;

/// <summary>Turns Windows' error codes into Danish the user can act on.</summary>
internal static class FileErrors
{
    public static IOException Explain(Exception error, string path)
    {
        var name = $"\"{Path.GetFileName(Path.TrimEndingDirectorySeparator(path))}\"";
        var message = (error.HResult & 0xFFFF) switch
        {
            2 or 3 => $"{name} findes ikke længere.",
            5 => $"Windows giver ikke lov til at ændre {name}. Den er beskyttet, eller noget i den er åbent i et andet program.",
            17 => $"{name} kan ikke flyttes til et andet drev på den måde. Kopiér den i stedet.",
            32 or 33 => $"{name} er åben i et andet program. Luk den, og prøv igen.",
            80 or 183 => $"Der findes allerede noget med navnet {name} i mappen.",
            112 => "Der er ikke plads på drevet.",
            206 => $"Stien til {name} er for lang for Windows.",
            _ => $"{name}: {error.Message}",
        };
        return error is FileNotFoundException ? new FileNotFoundException(message, path, error) : new IOException(message, error);
    }

    public static FileNotFoundException Missing(string path) =>
        new($"\"{Path.GetFileName(Path.TrimEndingDirectorySeparator(path))}\" findes ikke længere.", path);

    public static DirectoryNotFoundException MissingFolder(string path) =>
        new($"Mappen \"{Path.GetFileName(Path.TrimEndingDirectorySeparator(path))}\" findes ikke længere.");

    public static IOException Taken(string path) =>
        new($"Der findes allerede noget med navnet \"{Path.GetFileName(path)}\" i mappen.");
}
