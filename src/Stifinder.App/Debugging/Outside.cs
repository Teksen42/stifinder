#if DEBUG
using System.Windows;

namespace Stifinder.App.Debugging;

/// <summary>
/// <c>--udenfor 60</c> runs the demo for so many seconds with tray icon and hotkey and the window outside the screen, so the
/// program can be driven through UI Automation. The window can still take the keyboard focus: run it on a desktop of its own
/// (CreateDesktop) when somebody is working on the computer.
/// </summary>
internal sealed class Outside(int seconds)
{
    public static Outside? Requested { get; private set; }

    public static string[] TakeArguments(string[] arguments)
    {
        if (arguments is not ["--udenfor", var seconds, ..])
        {
            return arguments;
        }

        Requested = new Outside(int.Parse(seconds, System.Globalization.CultureInfo.InvariantCulture));
        return ["--demo", .. arguments[2..]];
    }

    public void Prepare(App app, Window window)
    {
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.ShowActivated = false;
        window.ShowInTaskbar = false;
        window.Left = -6000;
        window.Top = 200;
        _ = QuitLaterAsync();

        async Task QuitLaterAsync()
        {
            await Task.Delay(TimeSpan.FromSeconds(seconds));
            app.Quit();
        }
    }
}
#endif
