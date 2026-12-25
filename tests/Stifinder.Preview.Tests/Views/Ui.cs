using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Stifinder.Core.Drawing;
using Stifinder.Preview.Content;
using Stifinder.Preview.Files;

namespace Stifinder.Preview.Tests.Views;

/// <summary>One UI thread for all tests, as WPF allows only one application. Windows are off the screen and never take focus.</summary>
internal static class Ui
{
    private static readonly Lazy<Dispatcher> Thread = new(Start);

    public static Task RunAsync(Func<Task> test) => Thread.Value.InvokeAsync(test).Task.Unwrap();

    /// <summary>Shows a pane on the path and waits until the content is there.</summary>
    public static async Task WithPaneAsync(string? path, Func<PreviewPane, Task> test, double width = 600, double height = 700, IPreviewFiles? files = null, DrawingLimits? limits = null)
    {
        var pane = new PreviewPane(files ?? new DiskFiles(), PreviewSessionTiming.Usual with { Debounce = TimeSpan.FromMilliseconds(5) }, limits ?? DrawingLimits.Usual) { Path = path };
        var window = new Window
        {
            Content = pane,
            Width = width,
            Height = height,
            Left = SystemParameters.VirtualScreenLeft - 5000,
            Top = 0,
            ShowActivated = false,
            ShowInTaskbar = false,
            WindowStyle = WindowStyle.None,
        };
        window.Show();
        try
        {
            await SettleAsync(pane);
            await test(pane);
        }
        finally
        {
            window.Close();
        }
    }

    public static async Task SettleAsync(PreviewPane pane)
    {
        await pane.Loading;
        await pane.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
    }

    public static async Task WaitForAsync(Func<bool> condition)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!condition() && clock.Elapsed < TimeSpan.FromSeconds(30))
        {
            await Task.Delay(20);
        }

        Assert.True(condition());
    }

    /// <summary>The name of everything a screen reader finds from here and down.</summary>
    public static List<string> SpokenIn(UIElement root)
    {
        var names = new List<string>();
        var waiting = new Stack<AutomationPeer>([UIElementAutomationPeer.CreatePeerForElement(root)]);
        while (waiting.TryPop(out var peer))
        {
            names.Add(peer.GetName() ?? "");
            foreach (var child in peer.GetChildren() ?? [])
            {
                waiting.Push(child);
            }
        }

        return names;
    }

    public static IEnumerable<T> All<T>(DependencyObject parent)
        where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T found)
            {
                yield return found;
            }

            foreach (var below in All<T>(child))
            {
                yield return below;
            }
        }
    }

    /// <summary>Everything one can read in the pane right now.</summary>
    public static string TextOf(DependencyObject parent) =>
        string.Join('\n', All<TextBlock>(parent).Where(text => text.IsVisible).Select(text => new System.Windows.Documents.TextRange(text.ContentStart, text.ContentEnd).Text));

    private static Dispatcher Start()
    {
        var ready = new TaskCompletionSource<Dispatcher>();
        var thread = new System.Threading.Thread(() =>
        {
            var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown, ThemeMode = ThemeMode.Light };
            application.Startup += (_, _) => ready.SetResult(application.Dispatcher);
            application.Run();
        })
        { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return ready.Task.GetAwaiter().GetResult();
    }
}
