using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Stifinder.Preview.Tests;

/// <summary>Made-up pictures, PDF files and sounds.</summary>
internal static class SampleFiles
{
    /// <summary>A picture with a red left half and a blue right half.</summary>
    public static string Picture(string path, int width, int height, ushort orientation = 1, byte alpha = 255)
    {
        var pixels = new byte[width * height * 4];
        for (var i = 0; i < pixels.Length; i += 4)
        {
            var isLeft = i / 4 % width < width / 2;
            pixels[i] = isLeft ? (byte)0 : (byte)220;
            pixels[i + 2] = isLeft ? (byte)220 : (byte)0;
            pixels[i + 3] = alpha;
        }

        var bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4);
        BitmapEncoder encoder = Path.GetExtension(path) switch
        {
            ".jpg" => new JpegBitmapEncoder { QualityLevel = 95 },
            ".gif" => new GifBitmapEncoder(),
            ".tif" => new TiffBitmapEncoder(),
            _ => new PngBitmapEncoder(),
        };
        BitmapMetadata? metadata = null;
        if (orientation != 1)
        {
            metadata = new BitmapMetadata("jpg");
            metadata.SetQuery("/app1/ifd/{ushort=274}", orientation);
        }

        encoder.Frames.Add(BitmapFrame.Create(bitmap, null, metadata, null));
        using var stream = File.Create(path);
        encoder.Save(stream);
        return path;
    }

    /// <summary>A PDF file with one line of text on each page.</summary>
    public static string Pdf(string path, params string[] pages)
    {
        var objects = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            $"<< /Type /Pages /Count {pages.Length} /Kids [{string.Join(' ', pages.Select((_, i) => $"{4 + (i * 2)} 0 R"))}] >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
        };
        foreach (var page in pages)
        {
            var content = $"BT /F1 28 Tf 72 740 Td ({page}) Tj ET 0.2 0.3 0.8 rg 72 700 240 8 re f";
            objects.Add($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents {objects.Count + 2} 0 R /Resources << /Font << /F1 3 0 R >> >> >>");
            objects.Add($"<< /Length {content.Length} >>\nstream\n{content}\nendstream");
        }

        var text = new StringBuilder("%PDF-1.4\n");
        var offsets = new List<int>();
        for (var i = 0; i < objects.Count; i++)
        {
            offsets.Add(text.Length);
            text.Append(CultureInfo.InvariantCulture, $"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }

        var start = text.Length;
        text.Append(CultureInfo.InvariantCulture, $"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets)
        {
            text.Append(CultureInfo.InvariantCulture, $"{offset:D10} 00000 n \n");
        }

        text.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R >>\nstartxref\n{start}\n%%EOF\n");
        File.WriteAllText(path, text.ToString(), Encoding.Latin1);
        return path;
    }

    /// <summary>Sound with nothing to hear, so a test never makes noise.</summary>
    public static string Sound(string path, double seconds)
    {
        const int rate = 8000;
        var samples = (int)(rate * seconds);
        using var writer = new BinaryWriter(File.Create(path));
        writer.Write("RIFF"u8);
        writer.Write(36 + (samples * 2));
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(rate);
        writer.Write(rate * 2);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(samples * 2);
        writer.Write(new byte[samples * 2]);

        return path;
    }

    /// <summary>A silent MP3 file with a cover in front.</summary>
    public static string Music(string path, string title, string artist, string cover)
    {
        byte[] Text(string id, string text) => Frame(id, [1, 0xFF, 0xFE, .. System.Text.Encoding.Unicode.GetBytes(text)]);
        byte[] Frame(string id, byte[] content) => [.. System.Text.Encoding.ASCII.GetBytes(id), 0, (byte)(content.Length >> 16), (byte)(content.Length >> 8), (byte)content.Length, 0, 0, .. content];
        byte[] tag = [.. Text("TIT2", title), .. Text("TPE1", artist), .. Frame("APIC", [0, .. "image/jpeg\0"u8, 3, 0, .. File.ReadAllBytes(cover)])];
        byte[] silence = [0xFF, 0xFB, 0x90, 0x00, .. new byte[413]];
        var length = tag.Length;
        File.WriteAllBytes(path, [.. "ID3"u8, 3, 0, 0, (byte)(length >> 21 & 127), (byte)(length >> 14 & 127), (byte)(length >> 7 & 127), (byte)(length & 127), .. tag, .. Enumerable.Repeat(silence, 80).SelectMany(frame => frame)]);
        return path;
    }

    public static Color PixelAt(BitmapSource picture, double x, double y)
    {
        var bgra = new FormatConvertedBitmap(picture, PixelFormats.Bgra32, null, 0);
        var pixel = new byte[4];
        bgra.CopyPixels(new Int32Rect((int)(x * (picture.PixelWidth - 1)), (int)(y * (picture.PixelHeight - 1)), 1, 1), pixel, 4, 0);
        return Color.FromArgb(pixel[3], pixel[2], pixel[1], pixel[0]);
    }
}
