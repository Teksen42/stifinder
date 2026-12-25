using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Stifinder.Preview.Readers;

/// <summary>The colours of a picture without its shapes. Stretched behind the picture it looks like light through glass.</summary>
internal static class Glow
{
    private const int Side = 32;

    /// <summary>Safe on any thread when the picture is frozen.</summary>
    public static BitmapSource? Of(BitmapSource? picture)
    {
        if (picture is null)
        {
            return null;
        }

        var small = new TransformedBitmap(picture, new ScaleTransform(Side / (double)picture.PixelWidth, Side / (double)picture.PixelHeight));
        var bgra = new FormatConvertedBitmap(small, PixelFormats.Pbgra32, null, 0);
        var (width, height) = (bgra.PixelWidth, bgra.PixelHeight);
        var pixels = new byte[width * height * 4];
        bgra.CopyPixels(pixels, width * 4, 0);

        // Blurred here and not with an effect, which would be worked out again for every frame.
        for (var pass = 0; pass < 3; pass++)
        {
            pixels = Blur(pixels, width, height, 4, width);
            pixels = Blur(pixels, height, width, width * 4, height);
        }

        var glow = BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, null, pixels, width * 4);
        glow.Freeze();
        return glow;
    }

    /// <summary>One direction: each pixel becomes the mean of itself and the neighbours along the line.</summary>
    private static byte[] Blur(byte[] pixels, int length, int lines, int step, int width)
    {
        const int reach = 4;
        var lineStep = step == 4 ? width * 4 : 4;
        var blurred = new byte[pixels.Length];
        for (var line = 0; line < lines; line++)
        {
            for (var i = 0; i < length; i++)
            {
                for (var channel = 0; channel < 4; channel++)
                {
                    var sum = 0;
                    for (var k = -reach; k <= reach; k++)
                    {
                        sum += pixels[(line * lineStep) + (Math.Clamp(i + k, 0, length - 1) * step) + channel];
                    }

                    blurred[(line * lineStep) + (i * step) + channel] = (byte)(sum / ((2 * reach) + 1));
                }
            }
        }

        return blurred;
    }
}
