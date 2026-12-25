using System.Windows;
using System.Windows.Media;

namespace Stifinder.App.Theme;

/// <summary>Moves the knob of a switch from one end to the other.</summary>
internal static class Slide
{
    public static readonly DependencyProperty DistanceProperty = DependencyProperty.RegisterAttached(
        "Distance", typeof(double), typeof(Slide), new PropertyMetadata(0.0, (d, _) => Move(d, animate: false)));

    public static readonly DependencyProperty IsAtEndProperty = DependencyProperty.RegisterAttached(
        "IsAtEnd", typeof(bool?), typeof(Slide), new PropertyMetadata(false, (d, _) => Move(d, animate: true)));

    public static double GetDistance(DependencyObject element) => (double)element.GetValue(DistanceProperty);

    public static void SetDistance(DependencyObject element, double value) => element.SetValue(DistanceProperty, value);

    public static bool? GetIsAtEnd(DependencyObject element) => (bool?)element.GetValue(IsAtEndProperty);

    public static void SetIsAtEnd(DependencyObject element, bool? value) => element.SetValue(IsAtEndProperty, value);

    private static void Move(DependencyObject d, bool animate)
    {
        if (d is not FrameworkElement element)
        {
            return;
        }

        if (element.RenderTransform is not TranslateTransform move || move.IsFrozen)
        {
            element.RenderTransform = move = new TranslateTransform();
        }

        var x = GetIsAtEnd(d) == true ? GetDistance(d) : 0;
        if (animate && element.IsLoaded)
        {
            Motion.To(move, TranslateTransform.XProperty, x, 150);
        }
        else
        {
            move.X = x;
        }
    }
}

/// <summary>Lets an element fade and rise into place every time it is shown.</summary>
internal static class Enter
{
    public static readonly DependencyProperty IsOnProperty = DependencyProperty.RegisterAttached(
        "IsOn", typeof(bool), typeof(Enter), new PropertyMetadata(false, OnChanged));

    public static bool GetIsOn(DependencyObject element) => (bool)element.GetValue(IsOnProperty);

    public static void SetIsOn(DependencyObject element, bool value) => element.SetValue(IsOnProperty, value);

    private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is FrameworkElement element && (bool)e.NewValue)
        {
            element.IsVisibleChanged += (_, change) =>
            {
                if ((bool)change.NewValue)
                {
                    Motion.Enter(element, rise: 6, milliseconds: 160);
                }
            };
        }
    }
}
