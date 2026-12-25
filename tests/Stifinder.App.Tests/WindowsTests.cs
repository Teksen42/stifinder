using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Stifinder.App.Platform;
using Stifinder.App.Shell;
using Stifinder.Core;

namespace Stifinder.App.Tests;

/// <summary>
/// Against Windows itself. These change the clipboard, take a hotkey, show a window and a tray icon, so they only run when
/// they are asked for: <c>Stifinder.App.Tests.exe -explicit only -method NAME</c>. The clipboard belongs to the window
/// station, so another desktop does not protect it. The hotkey needs an interactive station and the tray icon a taskbar.
/// </summary>
public sealed partial class WindowsTests
{
    [Fact(Explicit = true)]
    public void Files_can_be_cut_to_the_clipboard_and_read_again() => UiThread.Run(() =>
    {
        var clipboard = new WindowsFileClipboard();
        string[] paths = [@"C:\Windows\notepad.exe", @"C:\Windows\Fonts"];

        clipboard.Set(paths, cut: true);
        var found = clipboard.Get();

        Assert.Equal(paths, found!.Paths);
        Assert.True(found.IsCut);
        Assert.Equal(paths, System.Windows.Clipboard.GetFileDropList().Cast<string>());
        clipboard.SetText("en sti");
        Assert.Null(clipboard.Get());
        clipboard.Clear();
        Assert.False(System.Windows.Clipboard.ContainsText());
        return Task.CompletedTask;
    });

    [Fact(Explicit = true)]
    public void A_hotkey_can_be_taken_once_and_is_given_back() => UiThread.Run(async () =>
    {
        const string Gesture = "Ctrl+Alt+Shift+9";
        using var messages = new MessageWindow();
        using var other = new MessageWindow();
        using var second = new GlobalHotkey(other);
        var pressed = 0;
        using (var first = new GlobalHotkey(messages))
        {
            first.Pressed += (_, _) => pressed++;
            Assert.True(first.TryUse(Gesture));
            Assert.False(second.TryUse(Gesture));
            Assert.Null(second.Active);

            // As Windows sends it. The number is the one the hotkey was registered with.
            PostMessageW(messages.Handle, 0x0312, 2, 0);
            await Wait.Until(() => pressed == 1);

            Assert.True(first.TryUse("Ctrl+Alt+Shift+8"));
            Assert.True(second.TryUse(Gesture));
        }
    });

    [Fact(Explicit = true)]
    public void The_window_comes_back_where_it_was_but_not_outside_the_screen() => UiThread.Run(async () =>
    {
        var root = Directory.CreateTempSubdirectory("stifinder-plads-").FullName;
        try
        {
            var state = new UiStateStore(new AppPaths(root));
            Assert.Equal((140, 130, 900, 640), await Place(state, new WindowPlace(140, 130, 900, 640, false)));
            Assert.Equal(new WindowPlace(140, 130, 900, 640, false), state.Current.Window);

            var (left, _, _, _) = await Place(state, new WindowPlace(-30000, 130, 900, 640, false));
            Assert.True(left > -5000);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    });

    [Fact(Explicit = true)]
    public void The_tray_icon_is_accepted_and_says_when_it_is_clicked() => UiThread.Run(async () =>
    {
        using var messages = new MessageWindow();
        using var tray = new TrayIcon(messages, "Stifinder prøve");
        var opened = 0;
        tray.Opened += (_, _) => opened++;

        PostMessageW(messages.Handle, 0x8001, 0, 0x0400);

        await Wait.Until(() => opened == 1);
        Assert.True(tray.IsShown);
    });

    private static async Task<(int Left, int Top, int Width, int Height)> Place(UiStateStore state, WindowPlace place)
    {
        state.Change(current => current with { Window = place });
        var window = new Window { Width = 500, Height = 400, ShowActivated = false, ShowInTaskbar = false };
        var placement = new WindowPlacement(window, state);
        window.SourceInitialized += (_, _) => placement.Restore();
        window.Show();
        await Task.Delay(100);
        placement.Save();
        GetWindowRect(new WindowInteropHelper(window).Handle, out var area);
        window.Close();
        return (area.Left, area.Top, area.Right - area.Left, area.Bottom - area.Top);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Area
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PostMessageW(nint window, uint message, nint wParam, nint lParam);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetWindowRect(nint window, out Area area);
}
