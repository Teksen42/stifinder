using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using Stifinder.Core.Indexing;
using Windows.Data.Pdf;
using Windows.Storage.Streams;
using Imaging = Windows.Graphics.Imaging;

namespace Stifinder.Core.Drawing;

/// <summary>
/// The other end of <see cref="DrawingHost"/>: draws in the reading process, with the parts of Windows that read files
/// made by strangers. Remembers the last PDF, so the next page of it comes quickly.
/// </summary>
internal sealed class DrawingWorker
{
    private const int WrongPassword = unchecked((int)0x8007052B);
    private const int NoSuchCodec = unchecked((int)0x88982F50);
    private const double OrdinaryPage = 1.414;

    /// <summary>How much of each end of a PDF is looked through for a lock.</summary>
    private const int EndOfPdf = 4 * 1024 * 1024;

    private (string Path, PdfDocument Document)? _kept;

    public DrawingReply Answer(DrawingRequest request)
    {
        try
        {
            return request.Kind switch
            {
                DrawingKind.PdfOpen => OpenPdf(request),
                DrawingKind.PdfPage => DrawPage(request),
                DrawingKind.Picture => PictureDrawing.Draw(request),
                DrawingKind.Sound or DrawingKind.Video => MediaDrawing.Read(request),
                _ => new DrawingReply(DrawingStatus.Broken),
            };
        }
        catch (CloudOnlyException)
        {
            return new DrawingReply(DrawingStatus.CloudOnly);
        }
#pragma warning disable CA1031 // Anything can come out of a broken file. The window decides what it means.
        catch (Exception e)
#pragma warning restore CA1031
        {
            return new DrawingReply(e.HResult switch
            {
                WrongPassword => DrawingStatus.Password,
                NoSuchCodec => DrawingStatus.Unknown,
                _ => ReadingWorker.IsPassing(e) ? DrawingStatus.Passing : DrawingStatus.Broken,
            });
        }
    }

    /// <summary>Height for each unit of width. Kept to what fits on a screen, whatever the file says.</summary>
    private static double HeightPerWidth(PdfPage page)
    {
        var ratio = page.Size.Height / page.Size.Width;
        return double.IsFinite(ratio) && ratio > 0 ? Math.Clamp(ratio, 0.05, 20) : OrdinaryPage;
    }

    private DrawingReply OpenPdf(DrawingRequest request)
    {
        _kept = null; // a file that is opened again may have changed
        using var file = SafeOpen.Read(request.Path);
        PdfDocument document;
        try
        {
            document = Document(request, file);
        }
        catch (Exception e) when (e.HResult != WrongPassword && !ReadingWorker.IsPassing(e) && IsLocked(file))
        {
            return new DrawingReply(DrawingStatus.Password);
        }

        if (document.PageCount == 0)
        {
            return new DrawingReply(DrawingStatus.Empty);
        }

        // The pages of a long document are nearly always alike, so the rest borrow the first height.
        var numbers = new double[1 + Math.Min((int)document.PageCount, DrawingProtocol.MostNumbers - 1)];
        numbers[0] = document.PageCount;
        for (var i = 1; i < numbers.Length; i++)
        {
            using var page = document.GetPage((uint)i - 1);
            numbers[i] = HeightPerWidth(page);
        }

        return new DrawingReply(DrawingStatus.Done) { Numbers = numbers };
    }

    private DrawingReply DrawPage(DrawingRequest request)
    {
        if (_kept is { } kept && kept.Path == request.Path)
        {
            return Draw(kept.Document, request);
        }

        using var file = SafeOpen.Read(request.Path);
        return Draw(Document(request, file), request);
    }

    /// <summary>The file is not held open between two pages: an ordinary one is kept in memory instead.</summary>
    private PdfDocument Document(DrawingRequest request, FileStream file)
    {
        if (file.Length > request.KeepInMemory)
        {
            return Load(file);
        }

        var bytes = new byte[file.Length];
        file.ReadExactly(bytes);
        var document = Load(new MemoryStream(bytes, writable: false));
        _kept = (request.Path, document);
        return document;
    }

    /// <summary>
    /// Windows only says that it is the password for the older kinds of lock. For the newest one (AES-256) and for those it
    /// does not know it can give numbers that are not described anywhere. A PDF with a lock says so itself, in plain text, in the list of its parts at the end of the file or, when it is made for the web, at the start.
    /// </summary>
    private static bool IsLocked(FileStream file)
    {
        var part = new byte[(int)Math.Min(file.Length, EndOfPdf)];
        foreach (var start in new[] { file.Length - part.Length, 0 })
        {
            file.Position = start;
            var read = file.ReadAtLeast(part, part.Length, throwOnEndOfStream: false);
            if (part.AsSpan(0, read).IndexOf("/Encrypt"u8) >= 0)
            {
                return true;
            }
        }

        return false;
    }

    private static PdfDocument Load(Stream stream) => PdfDocument.LoadFromStreamAsync(stream.AsRandomAccessStream()).AsTask().GetAwaiter().GetResult();

    private static DrawingReply Draw(PdfDocument document, DrawingRequest request)
    {
        if (request.Page >= document.PageCount)
        {
            return new DrawingReply(DrawingStatus.Broken);
        }

        using var page = document.GetPage((uint)request.Page);
        var ratio = HeightPerWidth(page);
        var width = Math.Min(request.Width, request.Height / ratio);
        using var drawn = new InMemoryRandomAccessStream();
        var options = new PdfPageRenderOptions
        {
            // Both of them, or Windows works the height out from the size in the file, which can be anything.
            DestinationWidth = (uint)Math.Max(1, width),
            DestinationHeight = (uint)Math.Clamp(Math.Round(width * ratio), 1, request.Height),
            BitmapEncoderId = Imaging.BitmapEncoder.BmpEncoderId,
            IsIgnoringHighContrast = true,
        };
        page.RenderToStreamAsync(drawn, options).AsTask().GetAwaiter().GetResult();

        drawn.Seek(0);
        var decoder = Imaging.BitmapDecoder.CreateAsync(drawn).AsTask().GetAwaiter().GetResult();
        var pixels = decoder.GetPixelDataAsync(
            Imaging.BitmapPixelFormat.Bgra8,
            Imaging.BitmapAlphaMode.Ignore,
            new Imaging.BitmapTransform(),
            Imaging.ExifOrientationMode.IgnoreExifOrientation,
            Imaging.ColorManagementMode.DoNotColorManage).AsTask().GetAwaiter().GetResult().DetachPixelData();
        return new DrawingReply(DrawingStatus.Done) { Picture = new DrawnPixels((int)decoder.PixelWidth, (int)decoder.PixelHeight, IsTransparent: false, pixels) };
    }
}
