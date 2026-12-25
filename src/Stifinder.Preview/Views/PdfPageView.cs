using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Stifinder.Preview.Readers;

namespace Stifinder.Preview.Views;

/// <summary>One page. Draws itself when it comes on screen, and sharper when it gets wider.</summary>
internal sealed class PdfPageView : FrameworkElement
{
    private const double Side = 14;
    private const double Gap = 14;
    private const double Widest = 900;

    public static readonly DependencyProperty PageProperty = DependencyProperty.Register(
        nameof(Page), typeof(int), typeof(PdfPageView), new FrameworkPropertyMetadata(-1, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => ((PdfPageView)d).Forget()));

    public static readonly DependencyProperty PagesProperty = DependencyProperty.Register(
        nameof(Pages), typeof(PdfPages), typeof(PdfPageView), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => ((PdfPageView)d).Forget()));

    public static readonly DependencyProperty PaperProperty = DependencyProperty.Register(
        nameof(Paper), typeof(Brush), typeof(PdfPageView), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly Brush[] Shadow = [.. new byte[] { 7, 9, 11 }.Select(Shade)];

    private BitmapSource? _picture;
    private CancellationTokenSource? _drawing;
    private int _askedWidth;
    private bool _hasFailed;

    public PdfPageView()
    {
        SetResourceReference(PaperProperty, PreviewResources.Paper);
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        Unloaded += (_, _) => Forget();
        Loaded += (_, _) => InvalidateArrange();
    }

    public int Page
    {
        get => (int)GetValue(PageProperty);
        set => SetValue(PageProperty, value);
    }

    public PdfPages? Pages
    {
        get => (PdfPages?)GetValue(PagesProperty);
        set => SetValue(PagesProperty, value);
    }

    public Brush? Paper
    {
        get => (Brush?)GetValue(PaperProperty);
        set => SetValue(PaperProperty, value);
    }

    internal bool IsDrawn => _picture is not null;

    // An ordinary page until the real one is known. With no height at all, every page of the file would seem to fit.
    private double Ratio => Pages is not null && Page >= 0 ? Pages.HeightPerWidth(Page) : 1.414;

    protected override Size MeasureOverride(Size availableSize)
    {
        var room = double.IsInfinity(availableSize.Width) ? Widest : availableSize.Width;
        var width = Math.Max(20, Math.Min(room - (2 * Side), Widest));
        return new Size(width + (2 * Side), Math.Round(width * Ratio) + Gap);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var pixels = (int)Math.Round((DesiredSize.Width - (2 * Side)) * VisualTreeHelper.GetDpi(this).DpiScaleX);
        if (IsLoaded && Pages is not null && pixels > 0 && pixels != _askedWidth)
        {
            _ = DrawAsync(pixels);
        }

        return finalSize;
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        var width = DesiredSize.Width - (2 * Side);
        var place = new Rect(Math.Round((ActualWidth - width) / 2), 0, Math.Max(0, width), Math.Max(0, ActualHeight - Gap));
        for (var i = 0; i < Shadow.Length; i++)
        {
            var spread = Shadow.Length - i;
            var shade = place;
            shade.Inflate(spread, spread);
            shade.Offset(0, 1);
            drawingContext.DrawRoundedRectangle(Shadow[i], null, shade, 4, 4);
        }

        drawingContext.DrawRectangle(Paper, null, place);
        if (_picture is not null)
        {
            drawingContext.DrawImage(_picture, place);
        }
        else if (_hasFailed)
        {
            var text = new FormattedText("Siden kan ikke vises", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 13, Brushes.DimGray, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            drawingContext.DrawText(text, new Point(place.Left + ((place.Width - text.Width) / 2), place.Top + ((place.Height - text.Height) / 2)));
        }
    }

    private async Task DrawAsync(int pixels)
    {
        _askedWidth = pixels;
        var mine = new CancellationTokenSource();
        Interlocked.Exchange(ref _drawing, mine)?.Cancel();
        var (pages, page) = (Pages!, Page);
        try
        {
            // A page that only passes by is not drawn, and neither is every step of a window being resized.
            await Task.Delay(_picture is null ? 30 : 180, mine.Token);
            var picture = await Task.Run(() => pages.DrawAsync(page, pixels, mine.Token), mine.Token);
            if (!mine.IsCancellationRequested)
            {
                // A sharper version that fails leaves the one that is there.
                _picture = picture ?? _picture;
                _hasFailed = _picture is null;
                InvalidateVisual();
            }
        }
        catch (OperationCanceledException)
        {
            // Scrolled away, or another width was asked for.
        }
    }

    private void Forget()
    {
        Interlocked.Exchange(ref _drawing, null)?.Cancel();
        _picture = null;
        _askedWidth = 0;
        _hasFailed = false;
    }

    private static Brush Shade(byte alpha)
    {
        var brush = new SolidColorBrush(Color.FromArgb(alpha, 0, 0, 0));
        brush.Freeze();
        return brush;
    }
}
