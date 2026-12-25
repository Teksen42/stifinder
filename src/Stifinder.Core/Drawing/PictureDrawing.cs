using System.Runtime.InteropServices.WindowsRuntime;
using Stifinder.Core.Indexing;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace Stifinder.Core.Drawing;

/// <summary>Pictures through the codecs Windows has. Only the first picture of an animation is read.</summary>
internal static class PictureDrawing
{
    /// <summary>About 16000 × 16000. A small file can claim to be far larger and keep the computer busy for minutes.</summary>
    private const long MostPixels = 260_000_000;

    private const uint MostIcons = 64;

    public static DrawingReply Draw(DrawingRequest request)
    {
        using var file = SafeOpen.Read(request.Path);
        using var source = file.AsRandomAccessStream();
        try
        {
            return DrawAsync(source, request.Width, request.Height).GetAwaiter().GetResult();
        }
        catch (OutOfMemoryException)
        {
            return new DrawingReply(DrawingStatus.TooLarge);
        }
    }

    /// <summary>The picture turned the right way, and no larger than the room for it. A small one is not made larger.</summary>
    public static async Task<DrawingReply> DrawAsync(IRandomAccessStream source, int roomWidth, int roomHeight)
    {
        var decoder = await BitmapDecoder.CreateAsync(source).AsTask().ConfigureAwait(false);
        var codec = decoder.DecoderInformation.CodecId;
        var frame = codec == BitmapDecoder.IcoDecoderId ? await LargestAsync(decoder).ConfigureAwait(false) : decoder;
        if ((long)frame.PixelWidth * frame.PixelHeight > MostPixels)
        {
            return new DrawingReply(DrawingStatus.TooLarge);
        }

        double width = frame.OrientedPixelWidth, height = frame.OrientedPixelHeight;
        var scale = Math.Min(1, Math.Min(roomWidth / width, roomHeight / height));
        var transform = new BitmapTransform { InterpolationMode = BitmapInterpolationMode.Fant };
        if (scale < 1)
        {
            // Measured before the picture is turned.
            var isTurned = frame.OrientedPixelWidth != frame.PixelWidth;
            transform.ScaledWidth = Side(frame.PixelWidth, isTurned ? roomHeight : roomWidth);
            transform.ScaledHeight = Side(frame.PixelHeight, isTurned ? roomWidth : roomHeight);
        }

        using var bitmap = await PixelsAsync(frame, transform).ConfigureAwait(false);
        var pixels = new byte[4 * bitmap.PixelWidth * bitmap.PixelHeight];
        bitmap.CopyToBuffer(pixels.AsBuffer());
        var pages = codec == BitmapDecoder.TiffDecoderId ? decoder.FrameCount : 1;
        return new DrawingReply(DrawingStatus.Done)
        {
            Numbers = [width, height, pages],
            Picture = new DrawnPixels(bitmap.PixelWidth, bitmap.PixelHeight, IsTransparent(pixels), pixels),
        };

        uint Side(uint side, int room) => (uint)Math.Clamp(Math.Round(side * scale), 1, room);
    }

    private static async Task<IBitmapFrameWithSoftwareBitmap> LargestAsync(BitmapDecoder decoder)
    {
        IBitmapFrameWithSoftwareBitmap largest = decoder;
        for (uint i = 0; i < Math.Min(decoder.FrameCount, MostIcons); i++)
        {
            var frame = await decoder.GetFrameAsync(i).AsTask().ConfigureAwait(false);
            largest = frame.PixelWidth > largest.PixelWidth ? frame : largest;
        }

        return largest;
    }

    private static async Task<SoftwareBitmap> PixelsAsync(IBitmapFrameWithSoftwareBitmap frame, BitmapTransform transform)
    {
        try
        {
            return await Read(ColorManagementMode.ColorManageToSRgb).ConfigureAwait(false);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // A broken colour profile is no reason not to show the picture.
            return await Read(ColorManagementMode.DoNotColorManage).ConfigureAwait(false);
        }

        Task<SoftwareBitmap> Read(ColorManagementMode colours) => frame.GetSoftwareBitmapAsync(
            BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, transform, ExifOrientationMode.RespectExifOrientation, colours).AsTask();
    }

    private static bool IsTransparent(byte[] pixels)
    {
        for (var i = 3; i < pixels.Length; i += 4)
        {
            if (pixels[i] < 250)
            {
                return true;
            }
        }

        return false;
    }
}
