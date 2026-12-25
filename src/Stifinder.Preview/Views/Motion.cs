using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;

namespace Stifinder.Preview.Views;

internal static class Motion
{
    private static readonly Duration Short = new(TimeSpan.FromMilliseconds(140));

    /// <summary>Follows "Show animations in Windows" and is off over a remote connection.</summary>
    public static bool IsOn => SystemParameters.ClientAreaAnimation && !SystemParameters.IsRemoteSession;

    public static void FadeIn(UIElement element)
    {
        if (IsOn)
        {
            element.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, element.Opacity, Short) { FillBehavior = FillBehavior.Stop });
        }
    }

    /// <summary>
    /// Puts new content in the panel. The old stays until the new covers it, so there is never an empty moment
    /// between two pictures.
    /// </summary>
    public static void Swap(Panel host, UIElement? next)
    {
        var old = host.Children.Cast<UIElement>().ToList();
        if (next is not null)
        {
            host.Children.Add(next);
        }

        foreach (var element in old)
        {
            element.IsHitTestVisible = false;
            if (!IsOn || !host.IsVisible)
            {
                host.Children.Remove(element);
                continue;
            }

            var fade = new DoubleAnimation(0, Short);
            fade.Completed += (_, _) => host.Children.Remove(element);
            element.BeginAnimation(UIElement.OpacityProperty, fade);
        }

        if (next is not null && host.IsVisible)
        {
            FadeIn(next);
        }
    }
}
