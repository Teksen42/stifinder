using System.Globalization;

namespace Stifinder.Core.Indexing;

/// <summary>
/// Writes what went wrong. Never the message of an exception, since some libraries quote the file they were reading,
/// and paths are masked like everything else.
/// </summary>
internal sealed class IndexLog(string path)
{
    private const long LargestFile = 1024 * 1024;
    private readonly Lock _gate = new();

    public void Write(string what, Exception? error = null, string? file = null)
    {
        var line = string.Create(CultureInfo.InvariantCulture, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} indeks: {what}");
        if (error is not null)
        {
            // From the reading process comes the name of the error it met, which says more than the name of ours.
            var name = error is ReadingFailedException failed ? failed.Kind : error.GetType().Name;
            line += $" ({CprMasker.Mask(name)}, 0x{error.HResult:X8})";
        }

        if (file is not null)
        {
            line += " " + CprMasker.Mask(file);
        }

        lock (_gate)
        {
            try
            {
                if (new FileInfo(path) is { Exists: true, Length: > LargestFile })
                {
                    File.Move(path, path + ".gammel", overwrite: true);
                }

                File.AppendAllText(path, line + Environment.NewLine);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // The log is not worth stopping for.
            }
        }
    }
}
