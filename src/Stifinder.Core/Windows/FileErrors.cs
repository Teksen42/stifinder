namespace Stifinder.Core.Windows;

/// <summary>
/// Turns Windows' error codes into Danish the user can act on. The code goes along in HResult, always as an ordinary
/// Windows error, so a caller such as the tidying can choose its own words from it.
/// </summary>
internal static class FileErrors
{
    private const int NotFound = 2;
    private const int PathNotFound = 3;
    private const int AccessDenied = 5;
    private const int OtherDrive = 17;
    private const int SharingViolation = 32;
    private const int LockViolation = 33;
    private const int FileExists = 80;
    private const int DiskFull = 112;
    private const int AlreadyExists = 183;
    private const int NameTooLong = 206;
    private const int FileTooLarge = 223;

    public static IOException Explain(Exception error, string path)
    {
        var code = CodeOf(error.HResult);
        return Make(Text(code, path) ?? $"Windows meldte en fejl ved {Name(path)}. Se, om alt ligger, som det skal, og prøv igen.", code, error.HResult, error, path);
    }

    /// <summary>The explanation of a code from Windows, or null when it is one we have no words for.</summary>
    public static IOException? Known(int hresult, string path)
    {
        var code = CodeOf(hresult);
        return Text(code, path) is { } message ? Make(message, code, hresult, null, path) : null;
    }

    public static FileNotFoundException Missing(string path) => new($"{Name(path)} findes ikke længere.", path) { HResult = HResultOf(NotFound) };

    public static DirectoryNotFoundException MissingFolder(string path) => new($"Mappen {Name(path)} findes ikke længere.") { HResult = HResultOf(PathNotFound) };

    public static IOException Taken(string path) => Known(HResultOf(AlreadyExists), path)!;

    public static bool IsTaken(Exception error) => CodeOf(error.HResult) is FileExists or AlreadyExists;

    private static IOException Make(string message, int code, int hresult, Exception? inner, string path)
    {
        var number = code == 0 ? hresult : HResultOf(code);
        return code == NotFound
            ? new FileNotFoundException(message, path, inner) { HResult = number }
            : new IOException(message, inner) { HResult = number };
    }

    private static string? Text(int code, string path)
    {
        var name = Name(path);
        return code switch
        {
            NotFound or PathNotFound => $"{name} findes ikke længere.",
            AccessDenied => $"Windows giver ikke lov til at ændre {name}. Den er beskyttet, eller noget i den er åbent i et andet program.",
            OtherDrive => $"{name} kan ikke flyttes til et andet drev på den måde. Kopiér den i stedet.",
            SharingViolation or LockViolation when Directory.Exists(path) => $"Noget i {name} er åbent i et andet program. Luk det, og prøv igen.",
            SharingViolation or LockViolation => $"{name} er åben i et andet program. Luk den, og prøv igen.",
            FileExists or AlreadyExists => $"Der findes allerede noget med navnet {name} i mappen.",
            DiskFull => "Der er ikke plads på drevet.",
            NameTooLong => $"Stien til {name} er for lang for Windows.",
            FileTooLarge => $"{name} er for stor til den slags drev.",
            _ => null,
        };
    }

    /// <summary>
    /// The ordinary Windows error, or 0 for something else. The last digits only mean that when the first ones say so:
    /// 0x80070020 is "open in another program", and 0x80270020 is "the target is a whole drive".
    /// </summary>
    private static int CodeOf(int hresult) => ((uint)hresult >> 16) switch
    {
        0x8007 => hresult & 0xFFFF,
        0x8027 => CopyEngine(hresult & 0xFFFF),
        _ => 0,
    };

    /// <summary>IFileOperation has numbers of its own (COPYENGINE_E_ in sherrors.h), one for the source and one for the target.</summary>
    private static int CopyEngine(int number) => number switch
    {
        0x02 or 0x21 or 0x22 or 0x3F => AccessDenied,
        0x23 or 0x24 => PathNotFound,
        0x27 or 0x28 => SharingViolation,
        0x29 or 0x2A or 0x2B or 0x2C => AlreadyExists,
        0x0E or 0x32 or 0x33 => DiskFull,
        0x1D or 0x1E or 0x38 or 0x3B or 0x3C => NameTooLong,
        0x0D => FileTooLarge,
        _ => 0,
    };

    private static int HResultOf(int code) => unchecked((int)0x80070000) | code;

    private static string Name(string path) => $"\"{Path.GetFileName(Path.TrimEndingDirectorySeparator(path))}\"";
}
