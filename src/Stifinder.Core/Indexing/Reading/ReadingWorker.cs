using System.Runtime.InteropServices;
using Stifinder.Core.Drawing;

namespace Stifinder.Core.Indexing;

/// <summary>
/// The reading process: the same program started once more, with nothing to do but read files it is asked about and
/// answer with their text, or draw them for the preview in the window (see <see cref="DrawingHost"/>).
/// <para>
/// Reading a PDF, an Office file or a picture means running a lot of code on a file made by a stranger. A file made
/// for it can use all the memory, never finish, or stop the process outright, and none of that can be caught from
/// inside. So it happens here, where the worst a file can do is to stop this process. The program notices, writes the
/// file off, and starts a new reading process for the next one.
/// </para>
/// </summary>
public static partial class ReadingWorker
{
    /// <summary>The start argument that makes the program a reading process. Not for the user.</summary>
    public const string Argument = "--laeser";

    // The parsers recurse, and real documents can be deep. A hostile one that never stops only stops this process.
    private const int StackSize = 16 * 1024 * 1024;

    public static bool IsAskedFor(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        return args is [Argument];
    }

    /// <summary>
    /// The program to start as a reading process: this one. Null when it runs under "dotnet", where the program file is
    /// not ours, and the files are then read in the program itself.
    /// </summary>
    public static string? ProgramForThisProcess() =>
        Environment.ProcessPath is { } path && !Path.GetFileNameWithoutExtension(path).Equals("dotnet", StringComparison.OrdinalIgnoreCase) ? path : null;

    /// <summary>Answers requests on standard input until it is closed. Returns the exit code.</summary>
    public static int Run()
    {
        // No box on the screen when a file takes the process down. The program that started us finds out by itself.
        const uint FailCriticalErrors = 0x1, NoFaultBox = 0x2, NoOpenFileBox = 0x8000;
        _ = SetErrorMode(FailCriticalErrors | NoFaultBox | NoOpenFileBox);

        var input = Console.OpenStandardInput();
        var output = Console.OpenStandardOutput();

        // Standard output is the answers and nothing else, whatever a library might want to print.
        Console.SetOut(TextWriter.Null);
        Console.SetError(TextWriter.Null);

        var code = 0;
        var thread = new Thread(() => code = Serve(input, output), StackSize) { Name = "Stifinder: læseproces" };
        thread.Start();
        thread.Join();
        return code;
    }

    internal static int Serve(Stream input, Stream output)
    {
        try
        {
            var drawing = new DrawingWorker();
            while (input.ReadByte() is >= 0 and var first)
            {
                if (DrawingProtocol.IsRequest(first))
                {
                    DrawingProtocol.Write(output, drawing.Answer(DrawingProtocol.ReadRequest(first, input)));
                }
                else
                {
                    ReadingProtocol.Write(output, Answer(ReadingProtocol.ReadRequest(first, input)));
                }
            }

            return 0;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or ObjectDisposedException)
        {
            return 1; // the program is gone, or it was not the program that wrote to us
        }
    }

    private static ReadingReply Answer(ReadingRequest request)
    {
        try
        {
            if (request.IsPicture)
            {
                var text = request.Reader == FileReader.Pdf
                    ? PictureText.ReadPdf(request.Path, request.Limits, CancellationToken.None)
                    : PictureText.ReadPicture(request.Path, request.Limits, CancellationToken.None);
                return new ReadingReply(ReadingStatus.Read, text.Value, LooksScanned: false, "", 0);
            }

            var result = FileText.Read(request.Path, request.Reader, request.Limits, CancellationToken.None);
            return new ReadingReply(ReadingStatus.Read, result.Text, result.LooksScanned, "", 0);
        }
        catch (CloudOnlyException)
        {
            return Failed(ReadingStatus.CloudOnly, null);
        }
        catch (UglyToad.PdfPig.Exceptions.PdfDocumentEncryptedException e)
        {
            return Failed(ReadingStatus.Encrypted, e);
        }
#pragma warning disable CA1031 // Anything can come out of a broken file. The program decides what it means.
        catch (Exception e)
#pragma warning restore CA1031
        {
            return Failed(IsPassing(e) ? ReadingStatus.Passing : ReadingStatus.Broken, e.InnerException is { } inner && !IsPassing(e) ? inner : e);
        }
    }

    private static ReadingReply Failed(ReadingStatus status, Exception? error) =>
        new(status, "", LooksScanned: false, error?.GetType().Name ?? "", error?.HResult ?? 0);

    /// <summary>Locked by another program, or gone.</summary>
    internal static bool IsPassing(Exception e)
    {
        const int SharingViolation = unchecked((int)0x80070020);
        const int LockViolation = unchecked((int)0x80070021);
        return e is FileNotFoundException or DirectoryNotFoundException || (e is IOException && e.HResult is SharingViolation or LockViolation);
    }

    [LibraryImport("kernel32.dll")]
    private static partial uint SetErrorMode(uint mode);
}
