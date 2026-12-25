using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Stifinder.App.Theme;

/// <summary>All movement goes through here, so it stops when "Vis animationer i Windows" is off.</summary>
internal static class Motion
{
    private static readonly CubicEase EaseOut = Frozen();
    private static readonly DependencyProperty GoalProperty = DependencyProperty.RegisterAttached("Goal", typeof(double), typeof(Motion), new PropertyMetadata(0.0));

    public static bool IsOn => SystemParameters.ClientAreaAnimation && !IsPaused;

    /// <summary>Set while pictures are taken, so they show the end of every movement.</summary>
    public static bool IsPaused { get; set; }

    public static void To(DependencyObject target, DependencyProperty property, double value, int milliseconds, int delay = 0)
    {
        var animatable = (IAnimatable)target;
        if (!IsOn)
        {
            animatable.BeginAnimation(property, null);
            target.SetValue(property, value);
            return;
        }

        animatable.BeginAnimation(property, new DoubleAnimation(value, TimeSpan.FromMilliseconds(milliseconds))
        {
            EasingFunction = EaseOut,
            BeginTime = TimeSpan.FromMilliseconds(delay),
        });
    }

    public static void ToBrush(Brush brush, double opacity, int milliseconds)
    {
        // Asked on every move of the mouse, so nothing is started when it is already on its way there.
        if (GetGoal(brush) != opacity)
        {
            brush.SetValue(GoalProperty, opacity);
            To(brush, Brush.OpacityProperty, opacity, milliseconds);
        }
    }

    /// <summary>A page or card comes in: it fades and rises a few pixels.</summary>
    public static void Enter(FrameworkElement element, double rise = 10, int milliseconds = 200, int delay = 0)
    {
        if (!IsOn)
        {
            element.BeginAnimation(UIElement.OpacityProperty, null);
            element.Opacity = 1;
            return;
        }

        var move = new TranslateTransform(0, rise);
        element.RenderTransform = move;
        element.BeginAnimation(UIElement.OpacityProperty, null);
        element.Opacity = 0;
        To(element, UIElement.OpacityProperty, 1, milliseconds, delay);
        To(move, TranslateTransform.YProperty, 0, milliseconds, delay);
    }

    private static double GetGoal(Brush brush) => (double)brush.GetValue(GoalProperty);

    private static CubicEase Frozen()
    {
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        ease.Freeze();
        return ease;
    }
}
