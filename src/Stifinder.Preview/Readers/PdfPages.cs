using System.Collections.Concurrent;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Stifinder.Core.Drawing;
using Stifinder.Preview.Files;

namespace Stifinder.Preview.Readers;

/// <summary>
/// The pages of a PDF file, drawn one by one by Windows itself, but in a process of its own (see
/// <see cref="DrawingHost"/>). Scripts in the file are not run, and the file is not held open between two pages.
/// </summary>
internal sealed class PdfPages
{
    private readonly DrawingHost _drawing;
    private readonly string _path;
    private readonly PdfOutline _outline;

    // A page that was given up on is not tried again each time it is scrolled past. Each try costs ten seconds.
    private readonly ConcurrentDictionary<int, bool> _hopeless = new();

    private PdfPages(DrawingHost drawing, string path, PdfOutline outline)
    {
        _drawing = drawing;
        _path = path;
        _outline = outline;
    }

    public int Count => _outline.Pages;

    /// <exception cref="PreviewProblemException">The file has a password or is broken.</exception>
    /// <exception cref="CloudOnlyException">OneDrive freed up the space in the meantime.</exception>
    public static async Task<PdfPages> OpenAsync(DrawingHost drawing, string path, CancellationToken cancellationToken)
    {
        try
        {
            return new PdfPages(drawing, path, await drawing.OpenPdfAsync(path, cancellationToken).ConfigureAwait(false));
        }
        catch (DrawingException e)
        {
            throw e.Problem switch
            {
                DrawingProblem.CloudOnly => new CloudOnlyException(),
                DrawingProblem.Passing => new PreviewProblemException("PDF-filen kan ikke læses lige nu.", e),
                DrawingProblem.Password => new PreviewProblemException("Filen er beskyttet med adgangskode. Åbn filen for at se den.", e),
                DrawingProblem.Empty => new PreviewProblemException("PDF-filen har ingen sider.", e),
                DrawingProblem.TookTooLong => new PreviewProblemException("PDF-filen tager for lang tid at læse.", e),
                DrawingProblem.NoProcess => new PreviewProblemException("PDF-filer kan ikke vises lige nu.", e),
                _ => new PreviewProblemException("PDF-filen kan ikke vises. Den er måske ødelagt.", e),
            };
        }
    }

    public double HeightPerWidth(int page) => _outline.HeightPerWidth[page < _outline.HeightPerWidth.Count ? page : 0];

    /// <returns>Null when the page cannot be drawn, for example because the file is gone or Windows never finishes it.</returns>
    public async Task<BitmapSource?> DrawAsync(int page, int pixelWidth, CancellationToken cancellationToken)
    {
        if (_hopeless.ContainsKey(page))
        {
            return null;
        }

        try
        {
            return await _drawing.DrawPageAsync(_path, page, pixelWidth, ToPicture, cancellationToken).ConfigureAwait(false);
        }
        catch (DrawingException e)
        {
            if (e.Problem is DrawingProblem.TookTooLong or DrawingProblem.Broken)
            {
                _hopeless[page] = true;
            }

            return null;
        }
    }

    private static BitmapSource ToPicture(int width, int height, byte[] pixels)
    {
        var picture = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr32, null, pixels, width * 4);
        picture.Freeze();
        return picture;
    }
}
