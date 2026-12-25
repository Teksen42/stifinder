using System.Collections.Concurrent;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Stifinder.Core.Drawing;
using Stifinder.Preview.Files;
using static Stifinder.Core.Text.Speech;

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
                DrawingProblem.Passing => new PreviewProblemException(Say("PDF-filen kan ikke læses lige nu.", "The PDF cannot be read right now."), e),
                DrawingProblem.Password => new PreviewProblemException(Say(
                    "Filen er beskyttet med adgangskode. Åbn filen for at se den.",
                    "The file is protected with a password. Open the file to see it."), e),
                DrawingProblem.Empty => new PreviewProblemException(Say("PDF-filen har ingen sider.", "The PDF has no pages."), e),
                DrawingProblem.TookTooLong => new PreviewProblemException(Say("PDF-filen tager for lang tid at læse.", "The PDF takes too long to read."), e),
                DrawingProblem.NoProcess => new PreviewProblemException(Say("PDF-filer kan ikke vises lige nu.", "PDFs cannot be shown right now."), e),
                _ => new PreviewProblemException(Say("PDF-filen kan ikke vises. Den er måske ødelagt.", "The PDF cannot be shown. It may be damaged."), e),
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
