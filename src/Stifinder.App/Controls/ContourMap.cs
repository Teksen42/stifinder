using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Stifinder.App.Theme;
using static Stifinder.Core.Text.Speech;

namespace Stifinder.App.Controls;

/// <summary>
/// The map behind the front page. A new landscape every day, with the lines near the cursor lit up. The highest
/// point is always 170,86 m, because that is as high as Denmark gets.
/// </summary>
internal sealed class ContourMap : FrameworkElement, ILitElement
{
    public static readonly DependencyProperty LineProperty = Register<Brush?>(nameof(Line), null);
    public static readonly DependencyProperty LabelProperty = Register<Brush?>(nameof(Label), null);
    public static readonly DependencyProperty LightColorProperty = Register(nameof(LightColor), Colors.Transparent);

    private const double Radius = 210;

    /// <summary>The cards on the home page begin just below this. A wide window makes the map larger, so it is moved up instead.</summary>
    private const double LowestSummit = 234;

    // Drawing thousands of curves takes a processor core when it is done for every step of the mouse. So the map is
    // kept as two finished pictures, one plain and one lit, and the light is a hole that shows a little of the lit one.
    private readonly DrawingVisual _lines = new();
    private readonly DrawingVisual _litLines = new();
    private readonly BitmapCache _picture = new();
    private readonly BitmapCache _litPicture = new();
    private readonly ContainerVisual _hole = new();
    private readonly RectangleGeometry _nearLight = new();
    private readonly VisualCollection _parts;

    /// <summary>The map gets fainter downwards and is gone where the page begins.</summary>
    private static readonly LinearGradientBrush Fade = MakeFade();

    private readonly RadialGradientBrush _light = new()
    {
        MappingMode = BrushMappingMode.Absolute,
        RadiusX = Radius,
        RadiusY = Radius,
        Opacity = 0,
        GradientStops = [new GradientStop(Colors.Black, 0), new GradientStop(Colors.Transparent, 1)],
    };

    private Landscape? _landscape;
    private CursorLight? _cursor;
    private bool _isShown = true;

    public ContourMap()
    {
        _parts = new VisualCollection(this); // first, because the properties below ask about them
        IsHitTestVisible = false;
        ClipToBounds = true;
        _parts.Add(new ContainerVisual { CacheMode = _picture, Children = { _lines } });
        _parts.Add(_hole);
        _hole.Children.Add(new ContainerVisual { CacheMode = _litPicture, Children = { _litLines } });
        _hole.OpacityMask = _light;
        _hole.Clip = _nearLight;
        SetResourceReference(LineProperty, "Contour");
        SetResourceReference(LabelProperty, "Ink3");
        SetResourceReference(LightColorProperty, "EdgeGlowColor");
        Loaded += async (_, _) =>
        {
            _cursor = CursorLight.GetCurrent(this);
            _cursor?.Add(this);
            if (_landscape is null)
            {
                var day = DateOnly.FromDateTime(DateTime.Now).DayNumber;
                _landscape = await Task.Run(() => Contours.Create(day));
                InvalidateVisual();
            }
        };
        Unloaded += (_, _) =>
        {
            _cursor?.Remove(this);
            _cursor = null;
        };
    }

    public Brush? Line
    {
        get => (Brush?)GetValue(LineProperty);
        set => SetValue(LineProperty, value);
    }

    public Brush? Label
    {
        get => (Brush?)GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    public Color LightColor
    {
        get => (Color)GetValue(LightColorProperty);
        set => SetValue(LightColorProperty, value);
    }

    protected override int VisualChildrenCount => _parts.Count;

    protected override Visual GetVisualChild(int index) => _parts[index];

    /// <summary>Only the front page has a map. On the other pages it is taken away, because even a map nobody can see is drawn.</summary>
    public void Show(bool isShown)
    {
        _isShown = isShown;
        if (isShown)
        {
            Visibility = Visibility.Visible;
            if (_cursor is not null)
            {
                LightChanged(_cursor);
            }
        }

        Motion.To(this, OpacityProperty, isShown ? 1 : 0, 220, then: () =>
        {
            if (!_isShown)
            {
                Visibility = Visibility.Hidden;
            }
        });
    }

    public void LightChanged(CursorLight light)
    {
        if (!_isShown || !IsVisible)
        {
            return;
        }

        Motion.ToBrush(_light, light.IsOn ? 0.85 : 0, 220);
        if (light.From(this) is { } point)
        {
            _light.Center = _light.GradientOrigin = point;
            _nearLight.Rect = new Rect(point.X - Radius, point.Y - Radius, 2 * Radius, 2 * Radius);
        }
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        using var plain = _lines.RenderOpen();
        using var lit = _litLines.RenderOpen();
        if (_landscape is not { } landscape || Line is null || ActualWidth < 10)
        {
            return;
        }

        // The pictures are as sharp as the screen, also when Windows' text is made larger.
        _picture.RenderAtScale = _litPicture.RenderAtScale = PresentationSource.FromVisual(this)?.RootVisual is { } root && root.IsAncestorOf(this)
            ? TransformToAncestor(root) is MatrixTransform seen ? seen.Matrix.M11 : 1
            : 1;
        var (scale, top) = Fit(landscape);
        Draw(plain, Line, 1.8);
        Draw(lit, Frozen(LightColor), 1.6);
        var summit = new Point(landscape.Summit.X * scale, (landscape.Summit.Y * scale) + top);
        if (LightColor.A == 0 || summit.X > ActualWidth - 90 || summit.Y > LowestSummit + 1) // no lines in high contrast
        {
            return;
        }

        var mark = new StreamGeometry();
        using (var context = mark.Open())
        {
            context.BeginFigure(new Point(summit.X, summit.Y - 5), isFilled: true, isClosed: true);
            context.LineTo(new Point(summit.X + 5, summit.Y + 4), true, true);
            context.LineTo(new Point(summit.X - 5, summit.Y + 4), true, true);
        }

        plain.PushOpacityMask(Fade);
        plain.DrawGeometry(Label, null, mark);
        plain.DrawText(
            new FormattedText(Say("170,86 m", "170.86 m"), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Cascadia Mono"), 11, Label, VisualTreeHelper.GetDpi(this).PixelsPerDip),
            new Point(summit.X + 10, summit.Y - 8));
        plain.Pop();

        void Draw(DrawingContext context, Brush brush, double heavy)
        {
            context.PushClip(new RectangleGeometry(new Rect(RenderSize)));
            context.PushOpacityMask(Fade);
            context.PushTransform(new MatrixTransform(scale, 0, 0, scale, 0, top));
            context.DrawGeometry(null, new Pen(brush, 1 / scale), landscape.Lines);
            context.DrawGeometry(null, new Pen(brush, heavy / scale), landscape.HeavyLines);
            context.Pop();
            context.Pop();
            context.Pop();
        }
    }

    /// <summary>How much the map is enlarged to fill the place, and how far up it is moved. It always reaches the lower edge.</summary>
    private (double Scale, double Top) Fit(Landscape? landscape)
    {
        var scale = Math.Max(ActualWidth / Contours.Width, ActualHeight / Contours.Height);
        var wanted = Math.Min(0, LowestSummit - ((landscape?.Summit.Y ?? 0) * scale));
        return (scale, Math.Max(wanted, ActualHeight - (Contours.Height * scale)));
    }

    private static DependencyProperty Register<T>(string name, T otherwise) => DependencyProperty.Register(
        name, typeof(T), typeof(ContourMap), new FrameworkPropertyMetadata(otherwise, FrameworkPropertyMetadataOptions.AffectsRender));

    private static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static LinearGradientBrush MakeFade()
    {
        var fade = new LinearGradientBrush
        {
            MappingMode = BrushMappingMode.Absolute,
            EndPoint = new Point(0, 470),
            GradientStops = [new GradientStop(Colors.Black, 0), new GradientStop(Color.FromArgb(0xE0, 0, 0, 0), 0.45), new GradientStop(Colors.Transparent, 1)],
        };
        fade.Freeze();
        return fade;
    }
}
