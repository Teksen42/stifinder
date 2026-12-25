#if DEBUG
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Stifinder.App.Views;

namespace Stifinder.App.Debugging;

/// <summary>
/// How much of a processor core the window takes at rest, while the light follows a mouse, and while a list is
/// scrolled. It needs a window that Windows really draws, so it cannot run on a desktop of its own.
/// </summary>
internal sealed partial class Load(MainWindow window)
{
    private readonly List<string> _lines = [];

    public string Text => string.Join(Environment.NewLine, _lines);

    /// <summary>Keeps the window from ever taking the keyboard from what the user is doing.</summary>
    public static void NeverActivate(Window window)
    {
        const int ExtendedStyle = -20;
        const nint NoActivate = 0x08000000, ToolWindow = 0x80;
        var handle = new WindowInteropHelper(window).Handle;
        SetWindowLongPtrW(handle, ExtendedStyle, GetWindowLongPtrW(handle, ExtendedStyle) | NoActivate | ToolWindow);
    }

    /// <summary>Nothing moves.</summary>
    public Task RestAsync(string name) => MeasureAsync(name, 100, _ => { });

    /// <summary>The light goes around in the window, all the way around in three seconds.</summary>
    public Task MoveAsync(string name)
    {
        window.Light.Place(new Point(window.ActualWidth * 0.9, window.ActualHeight * 0.5));
        return MeasureAsync(name, 8, seconds => window.Light.MoveTo(new Point(
            window.ActualWidth * (0.55 + (0.35 * Math.Cos(seconds * Math.Tau / 3))),
            window.ActualHeight * (0.5 + (0.4 * Math.Sin(seconds * Math.Tau / 3))))));
    }

    /// <summary>The longest list in the window goes down for two seconds and up for two, twenty notches of the wheel a second.</summary>
    public Task ScrollAsync(string name)
    {
        var list = Find(window).Where(v => v.IsVisible).MaxBy(v => v.ScrollableHeight)!;
        return MeasureAsync(name, 50, seconds => list.ScrollToVerticalOffset(list.VerticalOffset + (seconds % 4 < 2 ? 48 : -48)));
    }

    private async Task MeasureAsync(string name, int every, Action<double> step)
    {
        const double Seconds = 3;
        var clock = Stopwatch.StartNew();
        var beat = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(every) };
        beat.Tick += (_, _) => step(clock.Elapsed.TotalSeconds);
        beat.Start();
        await Task.Delay(800);
        var ui = GetCurrentThreadId();
        var (allBefore, uiBefore) = Used(ui);
        var from = clock.Elapsed.TotalSeconds;
        await Task.Delay(TimeSpan.FromSeconds(Seconds));
        var (all, own) = Used(ui);
        var time = clock.Elapsed.TotalSeconds - from;
        beat.Stop();
        _lines.Add(string.Create(CultureInfo.InvariantCulture, $"{name,-26} {(all - allBefore) / time,7:N1} ms/s   heraf vinduets tråd {(own - uiBefore) / time,7:N1}"));
    }

    private static (double All, double Ui) Used(uint thread)
    {
        using var process = Process.GetCurrentProcess();
        var ui = process.Threads.Cast<ProcessThread>().First(t => t.Id == thread).TotalProcessorTime.TotalMilliseconds;
        return (process.TotalProcessorTime.TotalMilliseconds, ui);
    }

    private static IEnumerable<ScrollViewer> Find(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is ScrollViewer viewer)
            {
                yield return viewer;
            }

            foreach (var inner in Find(child))
            {
                yield return inner;
            }
        }
    }

    [LibraryImport("user32.dll")]
    private static partial nint GetWindowLongPtrW(nint window, int index);

    [LibraryImport("user32.dll")]
    private static partial nint SetWindowLongPtrW(nint window, int index, nint value);

    [LibraryImport("kernel32.dll")]
    private static partial uint GetCurrentThreadId();
}
#endif
