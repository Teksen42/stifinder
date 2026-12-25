using System.Windows.Media;
using System.Windows.Media.Imaging;
using Stifinder.Core.Drawing;
using Stifinder.Preview.Files;
using static Stifinder.Core.Text.Speech;

namespace Stifinder.Preview.Readers;

/// <param name="Image">About the size it is shown at, turned the right way and frozen.</param>
/// <param name="Width">Of the whole picture, as it is seen.</param>
/// <param name="Pages">More than one for a scanned TIFF file.</param>
internal sealed record Picture(BitmapSource Image, int Width, int Height, bool IsTransparent, int Pages);

/// <summary>
/// Pictures, read by Windows' codecs in a process of its own (see <see cref="DrawingHost"/>). A codec can be kept busy
/// for minutes by a small file, and what comes back from it here is only colours.
/// </summary>
internal static class PictureReader
{
    /// <param name="roomWidth">The room for the picture, in real pixels on screen.</param>
    /// <exception cref="PreviewProblemException">The picture cannot be read.</exception>
    /// <exception cref="CloudOnlyException">OneDrive freed up the space in the meantime.</exception>
    public static async Task<Picture> ReadAsync(DrawingHost drawing, string path, int roomWidth, int roomHeight, CancellationToken cancellationToken)
    {
        try
        {
            return await drawing.DrawPictureAsync(
                path,
                roomWidth,
                roomHeight,
                picture => new Picture(ToImage(picture), picture.FullWidth, picture.FullHeight, picture.IsTransparent, picture.Pages),
                cancellationToken).ConfigureAwait(false);
        }
        catch (DrawingException e)
        {
            throw e.Problem switch
            {
                DrawingProblem.CloudOnly => new CloudOnlyException(),
                DrawingProblem.Unknown => new PreviewProblemException(Say("Windows kan ikke læse dette billedformat.", "Windows cannot read this picture format."), e),
                DrawingProblem.TooLarge => new PreviewProblemException(Say("Billedet er for stort til at blive vist her.", "The picture is too large to be shown here."), e),
                DrawingProblem.TookTooLong => new PreviewProblemException(Say("Billedet tager for lang tid at læse.", "The picture takes too long to read."), e),
                DrawingProblem.Passing => new PreviewProblemException(Say("Billedet kan ikke læses lige nu.", "The picture cannot be read right now."), e),
                DrawingProblem.NoProcess => new PreviewProblemException(Say("Billeder kan ikke vises lige nu.", "Pictures cannot be shown right now."), e),
                _ => new PreviewProblemException(Say("Billedet kan ikke vises. Filen er måske ødelagt.", "The picture cannot be shown. The file may be damaged."), e),
            };
        }
    }

    public static BitmapSource ToImage(DrawnPicture picture)
    {
        var format = picture.IsTransparent ? PixelFormats.Pbgra32 : PixelFormats.Bgr32;
        var image = BitmapSource.Create(picture.Width, picture.Height, 96, 96, format, null, picture.Pixels, picture.Width * 4);
        image.Freeze();
        return image;
    }
}
