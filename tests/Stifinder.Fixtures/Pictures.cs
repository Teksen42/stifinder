using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Stifinder.Fixtures;

public static class Pictures
{
    /// <summary>A PNG with large black letters on white, easy for text recognition to read.</summary>
    public static void WithText(string path, params string[] lines)
    {
        var drawing = new DrawingVisual();
        using (var context = drawing.RenderOpen())
        {
            context.DrawRectangle(Brushes.White, null, new Rect(0, 0, 1200, 120 + (lines.Length * 90)));
            for (var i = 0; i < lines.Length; i++)
            {
                var text = new FormattedText(lines[i], CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Arial"), 56, Brushes.Black, 1);
                context.DrawText(text, new Point(60, 50 + (i * 90)));
            }
        }

        var bitmap = new RenderTargetBitmap(1200, 120 + (lines.Length * 90), 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(drawing);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new FileStream(path, FileMode.CreateNew);
        encoder.Save(stream);
    }
}
