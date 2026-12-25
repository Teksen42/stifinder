using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Stifinder.App.Controls;
using Stifinder.App.Platform;

namespace Stifinder.App.Tests;

/// <summary>The window may look alive, but it must not take a processor core to move the mouse through it.</summary>
public sealed class LightWorkTests
{
    [Fact]
    public void Only_the_piece_around_the_mouse_is_drawn_again() => UiThread.Run(() =>
    {
        var card = new GlassCard { Width = 1000, Height = 600 };
        using var window = Show(card, out var light);
        light.Place(new Point(500, 300));

        var layer = (DrawingVisual)VisualTreeHelper.GetChild(card, 0);
        Assert.InRange(layer.Clip.Bounds.Width, 1, 400);
        Assert.InRange(layer.Clip.Bounds.Height, 1, 400);
        Assert.True(layer.Clip.Bounds.Contains(new Point(500, 300)));
        return Task.CompletedTask;
    });

    [Fact]
    public void A_card_without_a_fill_can_be_hit_everywhere() => UiThread.Run(() =>
    {
        var card = new GlassCard { Width = 1000, Height = 600 };
        using var window = Show(card, out var light);
        light.Place(new Point(500, 300));

        Assert.Same(card, card.InputHitTest(new Point(20, 580)));
        return Task.CompletedTask;
    });

    [Fact]
    public void The_map_is_taken_away_on_the_other_pages_and_comes_back() => UiThread.Run(async () =>
    {
        var map = new ContourMap { Width = 1000, Height = 470 };
        using var window = Show(map, out _);

        map.Show(false);
        await Wait.Until(() => map.Visibility == Visibility.Hidden);

        map.Show(false);
        map.Show(true); // back again before it was gone
        await Wait.Until(() => map.Opacity == 1);
        await Task.Delay(300);
        Assert.Equal(Visibility.Visible, map.Visibility);
    });

    [Fact]
    public void The_light_reaches_the_mouse_in_few_steps() => UiThread.Run(async () =>
    {
        var counter = new Counter();
        using var window = Show(new Grid(), out var light);
        light.Place(new Point(0, 0));
        light.Add(counter);
        counter.Steps = 0;

        light.MoveTo(new Point(100, 0));
        await Wait.Until(() => light.Position == new Point(100, 0));

        Assert.InRange(counter.Steps, 1, 12); // it was 17 at 60 steps a second
    });

    [Fact]
    public void Memory_is_given_back_when_the_user_has_gone_on_to_something_else() => UiThread.Run(async () =>
    {
        var (used, times) = (1000L, 0);
        var rest = new MemoryRest(TimeSpan.FromMilliseconds(50), worthwhile: 100, () => used, () => times++);
        rest.UserLeft();
        rest.UserCame(); // only a glance at something else
        await Task.Delay(200);
        Assert.Equal(0, times);

        rest.UserLeft();
        await Wait.Until(() => times == 1);
        used += 99;
        await Task.Delay(200);
        Assert.Equal(1, times); // too little to be worth it

        used++; // new files have been read while nobody looked
        await Wait.Until(() => times == 2);
        rest.UserCame();
    });

    /// <summary>A window that only gets messages. It is never seen and never in front.</summary>
    private static HwndSource Show(FrameworkElement element, out CursorLight light)
    {
        var root = new Grid { Children = { element } };
        light = new CursorLight(root);
        var source = new HwndSource(new HwndSourceParameters("aldrig vist") { WindowStyle = 0, ParentWindow = new IntPtr(-3), Width = 1200, Height = 800 }) { RootVisual = root };
        root.UpdateLayout();
        if (element is ILitElement lit)
        {
            light.Add(lit);
        }

        return source;
    }

    private sealed class Counter : ILitElement
    {
        public int Steps { get; set; }

        public void LightChanged(CursorLight light) => Steps++;
    }
}
