using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Stifinder.App.Shell;

/// <summary>Remembers the size and place of the window. A place on a screen that is gone is not used.</summary>
internal sealed partial class WindowPlacement(Window window, UiStateStore state)
{
    private const uint NoZOrder = 4;
    private const uint NoActivate = 0x10;
    private const uint NullWhenOutside = 0;

    public void Restore()
    {
        if (state.Current.Window is not { Width: > 200, Height: > 200 } place)
        {
            return;
        }

        // At least a good piece of the title bar must be on a screen, or the window could not be moved back.
        var bar = new Area { Left = place.Left + 60, Top = place.Top + 4, Right = place.Left + Math.Max(120, place.Width - 200), Bottom = place.Top + 44 };
        if (MonitorFromRect(bar, NullWhenOutside) == 0)
        {
            return;
        }

        window.WindowStartupLocation = WindowStartupLocation.Manual;
        SetWindowPos(new WindowInteropHelper(window).Handle, 0, place.Left, place.Top, place.Width, place.Height, NoZOrder | NoActivate);
        if (place.IsMaximized)
        {
            window.WindowState = WindowState.Maximized;
        }
    }

    public void Save()
    {
        var info = new Placement { Length = (uint)Marshal.SizeOf<Placement>() };
        if (!GetWindowPlacement(new WindowInteropHelper(window).Handle, ref info))
        {
            return;
        }

        var normal = info.Normal;
        if (window.WindowState == WindowState.Normal && GetWindowRect(new WindowInteropHelper(window).Handle, out var now))
        {
            normal = now; // the saved placement does not know about a window that is snapped to a side
        }

        state.Change(current => current with
        {
            Window = new WindowPlace(normal.Left, normal.Top, normal.Right - normal.Left, normal.Bottom - normal.Top, window.WindowState == WindowState.Maximized),
        });
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Area
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Placement
    {
        public uint Length;
        public uint Flags;
        public uint Show;
        public int MinimizedX;
        public int MinimizedY;
        public int MaximizedX;
        public int MaximizedY;
        public Area Normal;
    }

    [LibraryImport("user32.dll")]
    private static partial nint MonitorFromRect(in Area area, uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetWindowPlacement(nint window, ref Placement placement);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetWindowRect(nint window, out Area area);
}
