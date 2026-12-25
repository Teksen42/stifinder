using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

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

/// <summary>
/// Lets a screen reader say what has changed. WPF keeps AutomationProperties.LiveSetting to itself until somebody raises
/// the event, so an element with a LiveSetting also has Spoken.On, bound to what the text comes from.
/// </summary>
internal static class Spoken
{
    public static readonly DependencyProperty OnProperty = DependencyProperty.RegisterAttached(
        "On", typeof(object), typeof(Spoken), new PropertyMetadata(null, OnChanged));

    public static object? GetOn(DependencyObject element) => element.GetValue(OnProperty);

    public static void SetOn(DependencyObject element, object? value) => element.SetValue(OnProperty, value);

    /// <summary>Says a text at once, such as the hit the arrows stand on while the keyboard is still in the search field.</summary>
    public static void Say(UIElement from, string text)
    {
        if (AutomationPeer.ListenerExists(AutomationEvents.Notification))
        {
            UIElementAutomationPeer.CreatePeerForElement(from)?.RaiseNotificationEvent(
                AutomationNotificationKind.ActionCompleted, AutomationNotificationProcessing.MostRecent, text, "Stifinder");
        }
    }

    private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is TextBlock text && AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
        {
            // Later, when the text itself has changed too and the element is shown.
            text.Dispatcher.InvokeAsync(
                () =>
                {
                    if (text.IsVisible && text.Text.Length > 0)
                    {
                        UIElementAutomationPeer.CreatePeerForElement(text)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
                    }
                },
                DispatcherPriority.Background);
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
