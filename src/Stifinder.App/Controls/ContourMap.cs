using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Stifinder.App.Theme;

namespace Stifinder.App.Controls;

/// <summary>
/// The map behind the front page. A new landscape every day, with the lines near the cursor lit up. The highest
/// point is always 170,86 m, because that is as high as Denmark gets.
/// </summary>
internal sealed class ContourMap : FrameworkElement, ILitElement
{
    public static readonly DependencyProperty LineProperty = Register<Brush?>(nameof(Line), null);
    public static readonly DependencyProperty LabelProperty = Register<Brush?>(nameof(Label), null);
    public static readonly DependencyProperty LightColorProperty = DependencyProperty.Register(
        nameof(LightColor), typeof(Color), typeof(ContourMap), new PropertyMetadata(Colors.Transparent, OnLightColorChanged));

    private const double Radius = 210;

    /// <summary>The cards on the home page begin just below this. A wide window makes the map larger, so it is moved up instead.</summary>
    private const double LowestSummit = 234;

    private readonly RadialGradientBrush _lightBrush = new()
    {
        MappingMode = BrushMappingMode.Absolute,
        RadiusX = Radius,
        RadiusY = Radius,
        Opacity = 0,
        GradientStops = [new GradientStop(Colors.Transparent, 0), new GradientStop(Colors.Transparent, 1)],
    };

    private Landscape? _landscape;
    private CursorLight? _light;

    public ContourMap()
    {
        IsHitTestVisible = false;
        ClipToBounds = true;
        SetResourceReference(LineProperty, "Contour");
        SetResourceReference(LabelProperty, "Ink3");
        SetResourceReference(LightColorProperty, "EdgeGlowColor");
        Loaded += async (_, _) =>
        {
            _light = CursorLight.GetCurrent(this);
            _light?.Add(this);
            if (_landscape is null)
            {
                var day = DateOnly.FromDateTime(DateTime.Now).DayNumber;
                _landscape = await Task.Run(() => Contours.Create(day));
                InvalidateVisual();
            }
        };
        Unloaded += (_, _) =>
        {
            _light?.Remove(this);
            _light = null;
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

    public void LightChanged(CursorLight light)
    {
        if (!IsVisible)
        {
            return;
        }

        Motion.ToBrush(_lightBrush, light.IsOn ? 0.85 : 0, 220);
        if (light.From(this) is { } point)
        {
            // The brush is used inside the scaled drawing, so the point goes the same way.
            var (scale, top) = Fit(_landscape);
            var local = new Point(point.X / scale, (point.Y - top) / scale);
            _lightBrush.Center = local;
            _lightBrush.GradientOrigin = local;
            _lightBrush.RadiusX = _lightBrush.RadiusY = Radius / scale;
        }
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        if (_landscape is not { } landscape || Line is null || ActualWidth < 10)
        {
            return;
        }

        var (scale, top) = Fit(landscape);
        drawingContext.PushTransform(new MatrixTransform(scale, 0, 0, scale, 0, top));
        drawingContext.DrawGeometry(null, new Pen(Line, 1 / scale), landscape.Lines);
        drawingContext.DrawGeometry(null, new Pen(Line, 1.8 / scale), landscape.HeavyLines);
        drawingContext.DrawGeometry(null, new Pen(_lightBrush, 1 / scale), landscape.Lines);
        drawingContext.DrawGeometry(null, new Pen(_lightBrush, 1.6 / scale), landscape.HeavyLines);
        drawingContext.Pop();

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

        drawingContext.DrawGeometry(Label, null, mark);
        drawingContext.DrawText(
            new FormattedText("170,86 m", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Cascadia Mono"), 11, Label, VisualTreeHelper.GetDpi(this).PixelsPerDip),
            new Point(summit.X + 10, summit.Y - 8));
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

    private static void OnLightColorChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var map = (ContourMap)d;
        var color = (Color)e.NewValue;
        map._lightBrush.GradientStops[0].Color = color;
        map._lightBrush.GradientStops[1].Color = Color.FromArgb(0, color.R, color.G, color.B);
    }
}
