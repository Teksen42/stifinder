using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Stifinder.App.Theme;

namespace Stifinder.App.Controls;

/// <summary>
/// A pane of glass: a thin fill, a fine light edge, and light from the cursor inside it and along its edge. The light is
/// a layer of its own, cut off just around the cursor, so moving it only draws that little piece of the window again.
/// </summary>
internal sealed class GlassCard : Decorator, ILitElement
{
    public static readonly DependencyProperty FillProperty = Register(nameof(Fill), default(Brush));
    public static readonly DependencyProperty EdgeProperty = Register(nameof(Edge), default(Brush));
    public static readonly DependencyProperty CornerProperty = Register(nameof(Corner), 12.0);
    public static readonly DependencyProperty EdgeWidthProperty = Register(nameof(EdgeWidth), 1.0);
    public static readonly DependencyProperty IsLitProperty = Register(nameof(IsLit), true);
    public static readonly DependencyProperty GlowColorProperty = Register(nameof(GlowColor), Colors.Transparent, OnColorChanged);
    public static readonly DependencyProperty EdgeGlowColorProperty = Register(nameof(EdgeGlowColor), Colors.Transparent, OnColorChanged);
    public static readonly DependencyProperty IsOrbitingProperty = Register(nameof(IsOrbiting), false, OnOrbitingChanged);
    public static readonly DependencyProperty OrbitProperty = DependencyProperty.Register(
        nameof(Orbit), typeof(double), typeof(GlassCard), new PropertyMetadata(0.0, (d, _) => ((GlassCard)d).PlaceOrbit()));

    public static readonly DependencyProperty PaddingProperty = DependencyProperty.Register(
        nameof(Padding), typeof(Thickness), typeof(GlassCard), new FrameworkPropertyMetadata(default(Thickness), FrameworkPropertyMetadataOptions.AffectsMeasure));

    private const double GlowRadius = 190;
    private const double EdgeRadius = 130;
    private readonly RadialGradientBrush _glow = MakeLight(GlowRadius);
    private readonly RadialGradientBrush _edgeGlow = MakeLight(EdgeRadius);
    private readonly DrawingVisual _lightLayer = new();
    private readonly RectangleGeometry _nearLight = new();
    private CursorLight? _light;

    public GlassCard()
    {
        _lightLayer.Clip = _nearLight;
        AddVisualChild(_lightLayer);
        SetResourceReference(GlowColorProperty, "GlowColor");
        SetResourceReference(EdgeGlowColorProperty, "EdgeGlowColor");
        Loaded += (_, _) =>
        {
            _light = CursorLight.GetCurrent(this);
            _light?.Add(this);
        };
        Unloaded += (_, _) =>
        {
            _light?.Remove(this);
            _light = null;
        };
    }

    public Brush? Fill
    {
        get => (Brush?)GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    public Brush? Edge
    {
        get => (Brush?)GetValue(EdgeProperty);
        set => SetValue(EdgeProperty, value);
    }

    public double Corner
    {
        get => (double)GetValue(CornerProperty);
        set => SetValue(CornerProperty, value);
    }

    public double EdgeWidth
    {
        get => (double)GetValue(EdgeWidthProperty);
        set => SetValue(EdgeWidthProperty, value);
    }

    public bool IsLit
    {
        get => (bool)GetValue(IsLitProperty);
        set => SetValue(IsLitProperty, value);
    }

    public Color GlowColor
    {
        get => (Color)GetValue(GlowColorProperty);
        set => SetValue(GlowColorProperty, value);
    }

    public Color EdgeGlowColor
    {
        get => (Color)GetValue(EdgeGlowColorProperty);
        set => SetValue(EdgeGlowColorProperty, value);
    }

    /// <summary>True while something is being thought about: the light then walks around the edge.</summary>
    public bool IsOrbiting
    {
        get => (bool)GetValue(IsOrbitingProperty);
        set => SetValue(IsOrbitingProperty, value);
    }

    public double Orbit
    {
        get => (double)GetValue(OrbitProperty);
        set => SetValue(OrbitProperty, value);
    }

    public Thickness Padding
    {
        get => (Thickness)GetValue(PaddingProperty);
        set => SetValue(PaddingProperty, value);
    }

    protected override int VisualChildrenCount => base.VisualChildrenCount + 1;

    protected override Visual GetVisualChild(int index) => index == 0 ? _lightLayer : base.GetVisualChild(index - 1);

    public void LightChanged(CursorLight light)
    {
        if (!IsLit)
        {
            return;
        }

        var opacity = light.IsOn ? 1.0 : 0.0;
        Motion.ToBrush(_glow, IsMouseOver || !Motion.IsOn ? opacity : 0, 200);
        if (IsOrbiting)
        {
            return;
        }

        Motion.ToBrush(_edgeGlow, opacity, 200);
        if (light.From(this) is { } point && point.X > -EdgeRadius && point.Y > -EdgeRadius && point.X < ActualWidth + EdgeRadius && point.Y < ActualHeight + EdgeRadius)
        {
            Place(point);
        }
        else
        {
            Place(new Point(-9999, -9999));
        }
    }

    protected override Size MeasureOverride(Size constraint)
    {
        var (x, y) = (Padding.Left + Padding.Right, Padding.Top + Padding.Bottom);
        if (Child is null)
        {
            return new Size(x, y);
        }

        Child.Measure(new Size(Math.Max(0, constraint.Width - x), Math.Max(0, constraint.Height - y)));
        return new Size(Child.DesiredSize.Width + x, Child.DesiredSize.Height + y);
    }

    protected override Size ArrangeOverride(Size arrangeSize)
    {
        Child?.Arrange(new Rect(
            Padding.Left,
            Padding.Top,
            Math.Max(0, arrangeSize.Width - Padding.Left - Padding.Right),
            Math.Max(0, arrangeSize.Height - Padding.Top - Padding.Bottom)));
        return arrangeSize;
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        var size = RenderSize;
        if (size.Width < 2 || size.Height < 2)
        {
            return;
        }

        // The edge is always a whole number of the screen's own pixels, so it stays fine at 150 % too.
        var scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        var line = Math.Max(1, Math.Floor(EdgeWidth * scale)) / scale;
        var corner = Math.Min(Corner, Math.Min(size.Width, size.Height) / 2);
        var outer = new Rect(size);
        var inner = new Rect(line / 2, line / 2, size.Width - line, size.Height - line);
        var innerCorner = Math.Max(0, corner - (line / 2));
        if (Fill is not null || IsLit)
        {
            drawingContext.DrawRoundedRectangle(Fill ?? Brushes.Transparent, null, outer, corner, corner); // the mouse can hit all of it
        }

        if (Edge is not null)
        {
            drawingContext.DrawRoundedRectangle(null, new Pen(Edge, line), inner, innerCorner, innerCorner);
        }

        using var light = _lightLayer.RenderOpen();
        if (IsLit)
        {
            light.DrawRoundedRectangle(_glow, null, outer, corner, corner);
        }

        if (IsLit || IsOrbiting)
        {
            light.DrawRoundedRectangle(null, new Pen(_edgeGlow, line), inner, innerCorner, innerCorner);
        }
    }

    private static DependencyProperty Register<T>(string name, T otherwise, PropertyChangedCallback? changed = null) => DependencyProperty.Register(
        name, typeof(T), typeof(GlassCard), new FrameworkPropertyMetadata(otherwise, FrameworkPropertyMetadataOptions.AffectsRender, changed));

    private static RadialGradientBrush MakeLight(double radius) => new()
    {
        MappingMode = BrushMappingMode.Absolute,
        RadiusX = radius,
        RadiusY = radius,
        Center = new Point(-9999, -9999),
        GradientOrigin = new Point(-9999, -9999),
        Opacity = 0,
        GradientStops = [new GradientStop(Colors.Transparent, 0), new GradientStop(Colors.Transparent, 1)],
    };

    private void Place(Point point)
    {
        _glow.Center = _glow.GradientOrigin = point;
        _edgeGlow.Center = _edgeGlow.GradientOrigin = point;
        _nearLight.Rect = new Rect(point.X - GlowRadius, point.Y - GlowRadius, 2 * GlowRadius, 2 * GlowRadius);
    }

    private static void OnColorChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var card = (GlassCard)d;
        var brush = e.Property == GlowColorProperty ? card._glow : card._edgeGlow;
        var color = (Color)e.NewValue;
        brush.GradientStops[0].Color = color;
        brush.GradientStops[1].Color = Color.FromArgb(0, color.R, color.G, color.B);
    }

    private static void OnOrbitingChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var card = (GlassCard)d;
        if ((bool)e.NewValue)
        {
            Motion.ToBrush(card._edgeGlow, 1, 160);
            card.PlaceOrbit();
            if (Motion.IsOn)
            {
                card.BeginAnimation(OrbitProperty, Motion.Endless(new DoubleAnimation(0, 1, TimeSpan.FromSeconds(2.6))));
            }

            return;
        }

        card.BeginAnimation(OrbitProperty, null);
        Motion.ToBrush(card._edgeGlow, 0, 160);
    }

    /// <summary>Walks once around the rectangle as <see cref="Orbit"/> goes from 0 to 1.</summary>
    private void PlaceOrbit()
    {
        if (!IsOrbiting)
        {
            return;
        }

        var (width, height) = (ActualWidth, ActualHeight);
        var way = Orbit * 2 * (width + height);
        var point = way switch
        {
            _ when way < width => new Point(way, 0),
            _ when way < width + height => new Point(width, way - width),
            _ when way < (2 * width) + height => new Point((2 * width) + height - way, height),
            _ => new Point(0, (2 * (width + height)) - way),
        };
        Place(point);
    }
}
