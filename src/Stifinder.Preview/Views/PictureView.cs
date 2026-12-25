using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Stifinder.Preview.Readers;

namespace Stifinder.Preview.Views;

/// <summary>A picture in the middle, never larger than it is, with quiet squares behind the parts one can see through.</summary>
internal sealed class PictureView : FrameworkElement
{
    private const double Edge = 14;

    public static readonly DependencyProperty CheckerProperty = DependencyProperty.Register(
        nameof(Checker), typeof(Brush), typeof(PictureView), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private readonly Picture _picture;
    private BitmapSource _image;

    public PictureView(Picture picture)
    {
        _picture = picture;
        _image = picture.Image;
        SetResourceReference(CheckerProperty, PreviewResources.Checker);
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
    }

    public Brush? Checker
    {
        get => (Brush?)GetValue(CheckerProperty);
        set => SetValue(CheckerProperty, value);
    }

    internal int PixelWidth => _image.PixelWidth;

    /// <summary>True when there is a sharper version to get for a pane of this size.</summary>
    public bool WantsSharper(Content.PreviewSize size)
    {
        var scale = Math.Min(1, Math.Min(size.Width / (double)_picture.Width, size.Height / (double)_picture.Height));
        return _picture.Width * scale > _image.PixelWidth * 1.15;
    }

    public void Replace(BitmapSource sharper)
    {
        _image = sharper;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        var edge = Math.Min(Edge, Math.Min(ActualWidth, ActualHeight) / 8);
        double width = _picture.Width / dpi.DpiScaleX, height = _picture.Height / dpi.DpiScaleY;
        var scale = Math.Min(1, Math.Min((ActualWidth - (2 * edge)) / width, (ActualHeight - (2 * edge)) / height));
        if (scale <= 0)
        {
            return;
        }

        width *= scale;
        height *= scale;

        // On whole pixels, so a screenshot at its own size is not blurred.
        var left = Math.Round((ActualWidth - width) / 2 * dpi.DpiScaleX) / dpi.DpiScaleX;
        var top = Math.Round((ActualHeight - height) / 2 * dpi.DpiScaleY) / dpi.DpiScaleY;
        var place = new Rect(left, top, width, height);
        var corner = Math.Min(8, Math.Min(width, height) / 8);
        drawingContext.PushClip(new RectangleGeometry(place, corner, corner));
        if (_picture.IsTransparent && Checker is { } checker)
        {
            drawingContext.DrawRectangle(Squares(checker, place), null, place);
        }

        drawingContext.DrawImage(_image, place);
        drawingContext.Pop();
    }

    private static DrawingBrush Squares(Brush colour, Rect place)
    {
        var two = new GeometryGroup { Children = { new RectangleGeometry(new Rect(0, 0, 8, 8)), new RectangleGeometry(new Rect(8, 8, 8, 8)) } };
        return new DrawingBrush(new GeometryDrawing(colour, null, two))
        {
            TileMode = TileMode.Tile,
            Viewport = new Rect(place.X, place.Y, 16, 16),
            ViewportUnits = BrushMappingMode.Absolute,
            Viewbox = new Rect(0, 0, 16, 16),
            ViewboxUnits = BrushMappingMode.Absolute,
        };
    }
}
