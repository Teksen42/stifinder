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

    internal static string Line(DateTime now, string where, Exception exception) =>
        string.Create(CultureInfo.InvariantCulture, $"{now:yyyy-MM-dd HH:mm:ss} {where}: {CprMasker.Mask(exception.ToString())}\n");

    public static void Error(string where, Exception exception)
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

                File.AppendAllText(_file, Line(DateTime.Now, where, exception));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // A log that cannot be written must not stop the program.
            }
        }
    }
}
