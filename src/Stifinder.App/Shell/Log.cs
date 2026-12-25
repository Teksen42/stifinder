using System.Globalization;
using Stifinder.Core.Indexing;

namespace Stifinder.App;

/// <summary>
/// Errors go to a text file next to the settings, so a crash can be understood later. Questions and file contents are not
/// logged. An error can quote the path of the file it is about, so personal numbers are masked here as everywhere else.
/// </summary>
internal static class Log
{
    private const long MaxBytes = 1_000_000;
    private static readonly Lock Gate = new();
    private static string? _file;

    public static void Use(string file) => _file = file;

    public static void Error(string where, Exception exception) => Write(Line(DateTime.Now, where, exception));

    /// <summary>For where an error could repeat something secret: only what kind of error it was is written.</summary>
    public static void ErrorKind(string where, Exception exception) => Write(Line(DateTime.Now, where, exception.GetType().Name));

    internal static string Line(DateTime now, string where, Exception exception) => Line(now, where, exception.ToString());

    private static string Line(DateTime now, string where, string what) =>
        string.Create(CultureInfo.InvariantCulture, $"{now:yyyy-MM-dd HH:mm:ss} {where}: {CprMasker.Mask(what)}\n");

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

                File.AppendAllText(_file, line);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // A log that cannot be written must not stop the program.
            }
        }
    }
}
