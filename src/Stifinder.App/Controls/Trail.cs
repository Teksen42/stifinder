using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Stifinder.App.Theme;

namespace Stifinder.App.Controls;

/// <summary>
/// The trail from the app icon, used to show progress: a winding line with a mark that walks along it. With a
/// <see cref="Value"/> it shows how far something has come, otherwise it wanders until it is done.
/// </summary>
internal sealed class Trail : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty = Register(nameof(Value), 0.0);
    public static readonly DependencyProperty IsWanderingProperty = Register(nameof(IsWandering), false, OnWanderingChanged);
    public static readonly DependencyProperty LineProperty = Register<Brush?>(nameof(Line), null);
    public static readonly DependencyProperty MarkProperty = Register<Brush?>(nameof(Mark), null);
    public static readonly DependencyProperty WavesProperty = Register(nameof(Waves), 2.0);
    private static readonly DependencyProperty PhaseProperty = Register("Phase", 0.0);

    public Trail()
    {
        SetResourceReference(LineProperty, "Ink3");
        SetResourceReference(MarkProperty, "Accent");
        IsVisibleChanged += (_, _) => Restart();
        Unloaded += (_, _) => BeginAnimation(PhaseProperty, null);
    }

    public double Value
    {
        get => (double)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public bool IsWandering
    {
        get => (bool)GetValue(IsWanderingProperty);
        set => SetValue(IsWanderingProperty, value);
    }

    public Brush? Line
    {
        get => (Brush?)GetValue(LineProperty);
        set => SetValue(LineProperty, value);
    }

    public Brush? Mark
    {
        get => (Brush?)GetValue(MarkProperty);
        set => SetValue(MarkProperty, value);
    }

    public double Waves
    {
        get => (double)GetValue(WavesProperty);
        set => SetValue(WavesProperty, value);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        if (ActualWidth < 12 || ActualHeight < 6 || Line is null || Mark is null)
        {
            return;
        }

        var done = IsWandering ? (Motion.IsOn ? (double)GetValue(PhaseProperty) : 0.62) : Math.Clamp(Value, 0, 1);
        drawingContext.PushOpacity(0.45);
        drawingContext.DrawGeometry(null, Round(Line, 1.5), Path(0, 1));
        drawingContext.Pop();
        drawingContext.DrawGeometry(null, Round(Mark, 2), Path(IsWandering ? Math.Max(0, done - 0.3) : 0, done));
        drawingContext.DrawEllipse(Mark, null, At(done), 3.5, 3.5);
    }

    private static Pen Round(Brush brush, double width) => new(brush, width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };

    private Point At(double share)
    {
        var swing = (ActualHeight / 2) - 4;
        return new(4 + (share * (ActualWidth - 8)), (ActualHeight / 2) + (Math.Sin(share * Math.Tau * Waves) * swing));
    }

    private StreamGeometry Path(double from, double to)
    {
        var path = new StreamGeometry();
        using (var context = path.Open())
        {
            context.BeginFigure(At(from), isFilled: false, isClosed: false);
            var steps = Math.Max(2, (int)((to - from) * 60));
            for (var i = 1; i <= steps; i++)
            {
                context.LineTo(At(from + ((to - from) * i / steps)), isStroked: true, isSmoothJoin: true);
            }
        }

        path.Freeze();
        return path;
    }

    private static DependencyProperty Register<T>(string name, T otherwise, PropertyChangedCallback? changed = null) => DependencyProperty.Register(
        name, typeof(T), typeof(Trail), new FrameworkPropertyMetadata(otherwise, FrameworkPropertyMetadataOptions.AffectsRender, changed));

    private static void OnWanderingChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((Trail)d).Restart();

    private void Restart()
    {
        BeginAnimation(PhaseProperty, IsWandering && IsVisible && Motion.IsOn
            ? new DoubleAnimation(0, 1, TimeSpan.FromSeconds(1.5))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
            }
            : null);
    }
}
