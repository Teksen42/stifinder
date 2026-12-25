using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media.Imaging;
using Windows.Data.Pdf;
using Windows.Storage.Streams;
using BmpEncoder = Windows.Graphics.Imaging.BitmapEncoder;

namespace Stifinder.Preview.Readers;

/// <summary>
/// The pages of a PDF file, drawn one by one by Windows itself. Scripts in the file are not run. The file is never
/// held open: a normal one is kept in memory, and a large one is opened again for each page.
/// </summary>
[SuppressMessage("Design", "CA1001", Justification = "A SemaphoreSlim only needs to be disposed when its wait handle is used.")]
internal sealed class PdfPages
{
    public const long KeepInMemory = 64 * 1024 * 1024;
    private const int MostMeasured = 400;
    private const int WrongPassword = unchecked((int)0x8007052B);

    private readonly Func<Stream> _open;
    private readonly PdfDocument? _kept;
    private readonly double[] _heights;
    private readonly SemaphoreSlim _oneAtATime = new(1, 1);

    private PdfPages(Func<Stream> open, PdfDocument? kept, int count, double[] heights)
    {
        _open = open;
        _kept = kept;
        _heights = heights;
        Count = count;
    }

    public int Count { get; }

    /// <param name="open">Opens the file, which is closed again before the method returns.</param>
    /// <param name="keepInMemory">The largest file, in bytes, that is kept in memory.</param>
    /// <exception cref="PreviewProblemException">The file has a password or is broken.</exception>
    public static async Task<PdfPages> OpenAsync(Func<Stream> open, long keepInMemory, CancellationToken cancellationToken)
    {
        await using var stream = open();
        var isKept = stream.Length <= keepInMemory;
        var source = stream;
        if (isKept)
        {
            var bytes = new byte[stream.Length];
            await stream.ReadExactlyAsync(bytes, cancellationToken).ConfigureAwait(false);
            source = new MemoryStream(bytes, writable: false);
        }

        try
        {
            var document = await PdfDocument.LoadFromStreamAsync(source.AsRandomAccessStream()).AsTask(cancellationToken).ConfigureAwait(false);
            if (document.PageCount == 0)
            {
                throw new PreviewProblemException("PDF-filen har ingen sider.");
            }

            // The pages of a long document are nearly always alike, so the rest borrow the first height.
            var heights = new double[Math.Min((int)document.PageCount, MostMeasured)];
            for (var i = 0; i < heights.Length; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                using var page = document.GetPage((uint)i);
                heights[i] = page.Size.Width > 0 ? Math.Clamp(page.Size.Height / page.Size.Width, 0.05, 20) : 1.414;
            }

            return new PdfPages(open, isKept ? document : null, (int)document.PageCount, heights);
        }
        catch (COMException e) when (e.HResult == WrongPassword)
        {
            throw new PreviewProblemException("PDF-filen er beskyttet med adgangskode.", e);
        }
        catch (Exception e) when (e is COMException or ArgumentException or InvalidOperationException or IOException or UnauthorizedAccessException or OutOfMemoryException)
        {
            throw new PreviewProblemException("PDF-filen kan ikke vises. Den er måske ødelagt.", e);
        }
    }

    public double HeightPerWidth(int page) => _heights[page < _heights.Length ? page : 0];

    /// <returns>Null when the page cannot be drawn, for example because the file is gone.</returns>
    public async Task<BitmapSource?> DrawAsync(int page, int pixelWidth, CancellationToken cancellationToken)
    {
        await _oneAtATime.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_kept is not null)
            {
                return await DrawAsync(_kept, page, pixelWidth, cancellationToken).ConfigureAwait(false);
            }

            await using var stream = _open();
            var document = await PdfDocument.LoadFromStreamAsync(stream.AsRandomAccessStream()).AsTask(cancellationToken).ConfigureAwait(false);
            return page < document.PageCount ? await DrawAsync(document, page, pixelWidth, cancellationToken).ConfigureAwait(false) : null;
        }
        catch (Exception e) when (e is COMException or ArgumentException or InvalidOperationException or IOException or UnauthorizedAccessException or OutOfMemoryException or NotSupportedException)
        {
            return null;
        }
        finally
        {
            _oneAtATime.Release();
        }
    }

    private async Task<BitmapSource> DrawAsync(PdfDocument document, int number, int pixelWidth, CancellationToken cancellationToken)
    {
        // A page can be very tall, so the area is what is limited.
        var height = pixelWidth * HeightPerWidth(number);
        var shrink = Math.Min(1, Math.Sqrt(24_000_000 / (pixelWidth * height)));
        using var page = document.GetPage((uint)number);
        using var drawn = new InMemoryRandomAccessStream();
        var options = new PdfPageRenderOptions
        {
            DestinationWidth = (uint)Math.Max(1, pixelWidth * shrink),
            BitmapEncoderId = BmpEncoder.BmpEncoderId,
            IsIgnoringHighContrast = true,
        };
        await page.RenderToStreamAsync(drawn, options).AsTask(cancellationToken).ConfigureAwait(false);

        drawn.Seek(0);
        var picture = new BitmapImage();
        picture.BeginInit();
        picture.CacheOption = BitmapCacheOption.OnLoad;
        picture.StreamSource = drawn.AsStreamForRead();
        picture.EndInit();
        picture.Freeze();
        return picture;
    }
}
