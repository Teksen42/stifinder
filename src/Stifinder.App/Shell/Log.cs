using System.Globalization;

namespace Stifinder.App;

/// <summary>Errors go to a text file next to the settings, so a crash can be understood later. Questions and file contents are not logged.</summary>
internal static class Log
{
    private const long MaxBytes = 1_000_000;
    private static readonly Lock Gate = new();
    private static string? _file;

    public static void Use(string file) => _file = file;

    public static void Error(string where, Exception exception) => Write($"{where}: {exception}");

    /// <summary>For where an error could repeat something secret: only what kind of error it was is written.</summary>
    public static void ErrorKind(string where, Exception exception) => Write($"{where}: {exception.GetType().Name}");

    private static void Write(string line)
    {
        if (_file is null)
        {
            return;
        }

        lock (Gate)
        {
            try
            {
                if (File.Exists(_file) && new FileInfo(_file).Length > MaxBytes)
                {
                    File.Move(_file, _file + ".gammel", overwrite: true);
                }

                File.AppendAllText(_file, string.Create(CultureInfo.InvariantCulture, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {line}\n"));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // A log that cannot be written must not stop the program.
            }
        }
    }
}
