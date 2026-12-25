using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Stifinder.App.Theme;

namespace Stifinder.App.Tests;

public sealed class CaretRestTests
{
    [Fact]
    public void The_cursor_in_a_text_field_stands_still_after_a_while_and_blinks_again_when_it_moves() => UiThread.Run(async () =>
    {
        var box = new TextBox { Text = "kontrakt", Width = 200 };
        var root = new Grid { Children = { box } };

        // A window that only gets messages can have the keyboard on its own thread, and is never seen or in front.
        using var source = new HwndSource(new HwndSourceParameters("aldrig vist") { WindowStyle = 0, ParentWindow = new IntPtr(-3), Width = 300, Height = 100 }) { RootVisual = root };
        CaretRest.Watch(root, TimeSpan.FromMilliseconds(300));
        Assert.Same(box, Keyboard.Focus(box));
        await Wait.Until(() => IsBlinking(box));

        await Wait.Until(() => !IsBlinking(box) && Cursor(box)!.Opacity == 1);

        box.CaretIndex = 3;
        await Wait.Until(() => IsBlinking(box));
        await Wait.Until(() => !IsBlinking(box));
    });

    private static UIElement? Cursor(DependencyObject at) => at.GetType().Name == "CaretSubElement" ? (UIElement)at : Enumerable
        .Range(0, VisualTreeHelper.GetChildrenCount(at)).Select(i => Cursor(VisualTreeHelper.GetChild(at, i))).FirstOrDefault(found => found is not null);

    private static bool IsBlinking(DependencyObject box) => CaretRest.BlinkingIn(box)?.CurrentState == ClockState.Active;
}
