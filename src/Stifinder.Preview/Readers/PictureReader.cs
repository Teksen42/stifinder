using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Stifinder.Preview.Readers;

/// <param name="Image">Decoded at about the size it is shown at, turned the right way and frozen.</param>
/// <param name="Width">Of the whole picture, as it is seen.</param>
/// <param name="Pages">More than one for a scanned TIFF file.</param>
internal sealed record Picture(BitmapSource Image, int Width, int Height, bool IsTransparent, int Pages);

/// <summary>Pictures through the codecs Windows has. Only the first picture of an animation is read.</summary>
internal static class PictureReader
{
    /// <summary>About 16000 × 16000. A small file can claim to be far larger and keep the computer busy for minutes.</summary>
    private const long MostPixels = 260_000_000;

    /// <param name="stream">Must be able to seek. Not used after the method returns.</param>
    /// <param name="boxWidth">The room for the picture, in real pixels on screen.</param>
    /// <exception cref="PreviewProblemException">The picture cannot be read.</exception>
    public static Picture Read(Stream stream, int boxWidth, int boxHeight)
    {
        try
        {
            return Decode(stream, boxWidth, boxHeight);
        }
        catch (NotSupportedException e)
        {
            throw new PreviewProblemException("Windows kan ikke læse dette billedformat.", e);
        }
        catch (Exception e) when (e is FileFormatException or COMException or ArgumentException or OverflowException or InvalidOperationException or OutOfMemoryException or IOException or UnauthorizedAccessException)
        {
            throw new PreviewProblemException("Billedet kan ikke vises. Filen er måske ødelagt.", e);
        }
    }

    private static Picture Decode(Stream stream, int boxWidth, int boxHeight)
    {
        var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
        if (decoder.Frames.Count == 0)
        {
            throw new FileFormatException();
        }

        var isIcon = decoder is IconBitmapDecoder;
        var frame = isIcon ? decoder.Frames.MaxBy(f => f.PixelWidth)! : decoder.Frames[0];
        if ((long)frame.PixelWidth * frame.PixelHeight > MostPixels)
        {
            throw new PreviewProblemException("Billedet er for stort til at blive vist her.");
        }

        var orientation = Orientation(frame);
        var isTurned = orientation >= 5;
        var (width, height) = isTurned ? (frame.PixelHeight, frame.PixelWidth) : (frame.PixelWidth, frame.PixelHeight);
        var scale = Math.Min(1, Math.Min(Math.Max(boxWidth, 16) / (double)width, Math.Max(boxHeight, 16) / (double)height));
        var decodeWidth = Math.Max(1, (int)Math.Round(frame.PixelWidth * scale));

        BitmapSource image = isIcon ? new CachedBitmap(frame, BitmapCreateOptions.None, BitmapCacheOption.OnLoad) : Load(stream, scale < 1 ? decodeWidth : 0);
        image = Turn(image, orientation);
        image.Freeze();
        return new Picture(image, width, height, HasTransparency(image), decoder is TiffBitmapDecoder ? decoder.Frames.Count : 1);
    }

    private static BitmapImage Load(Stream stream, int decodeWidth)
    {
        try
        {
            return Load(BitmapCreateOptions.None);
        }
        catch (Exception e) when (e is not (NotSupportedException or OutOfMemoryException))
        {
            // A broken colour profile is no reason not to show the picture.
            return Load(BitmapCreateOptions.IgnoreColorProfile);
        }

        BitmapImage Load(BitmapCreateOptions options)
        {
            stream.Position = 0;
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.CreateOptions = options;
            image.DecodePixelWidth = decodeWidth;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            return image;
        }
    }

    /// <summary>1 to 8, as cameras write it. Above 4 the picture lies on its side.</summary>
    private static int Orientation(BitmapFrame frame)
    {
        try
        {
            return (frame.Metadata as BitmapMetadata)?.GetQuery("System.Photo.Orientation") is ushort value and >= 1 and <= 8 ? value : 1;
        }
        catch (Exception e) when (e is NotSupportedException or ArgumentException or InvalidOperationException or IOException or COMException)
        {
            return 1;
        }
    }

    private static BitmapSource Turn(BitmapSource image, int orientation)
    {
        var turn = orientation switch
        {
            2 => new Matrix(-1, 0, 0, 1, 0, 0),
            3 => new Matrix(-1, 0, 0, -1, 0, 0),
            4 => new Matrix(1, 0, 0, -1, 0, 0),
            5 => new Matrix(0, 1, 1, 0, 0, 0),
            6 => new Matrix(0, 1, -1, 0, 0, 0),
            7 => new Matrix(0, -1, -1, 0, 0, 0),
            8 => new Matrix(0, -1, 1, 0, 0, 0),
            _ => Matrix.Identity,
        };
        return turn.IsIdentity
            ? image
            : new CachedBitmap(new TransformedBitmap(image, new MatrixTransform(turn)), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
    }

    private static bool HasTransparency(BitmapSource image)
    {
        if (image.Format != PixelFormats.Bgra32 && image.Format != PixelFormats.Pbgra32 && image.Format != PixelFormats.Rgba64
            && image.Format != PixelFormats.Prgba64 && (image.Palette is null || image.Palette.Colors.All(colour => colour.A == 255)))
        {
            return false;
        }

        var bgra = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
        var stride = bgra.PixelWidth * 4;
        var row = new byte[stride];
        for (var y = 0; y < bgra.PixelHeight; y++)
        {
            bgra.CopyPixels(new Int32Rect(0, y, bgra.PixelWidth, 1), row, stride, 0);
            for (var x = 3; x < stride; x += 4)
            {
                if (row[x] < 250)
                {
                    return true;
                }
            }
        }

        return false;
    }
}
