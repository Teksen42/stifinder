using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Stifinder.App.Theme;

namespace Stifinder.App.Platform;

/// <summary>What WPF cannot do by itself: the glass behind the window, a dark frame, and Windows' snap menu on the maximize button.</summary>
internal static partial class WindowFrame
{
    private const int UseDarkFrame = 20;
    private const int CornerPreference = 33;
    private const int SystemBackdrop = 38;
    private const int BackdropNone = 1;
    private const int BackdropMica = 2;
    private const int RoundCorners = 2;

    /// <summary>Lets Mica through where the window draws nothing. Returns true when there is something to let through.</summary>
    public static bool ApplyBackdrop(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        var source = HwndSource.FromHwnd(handle);
        if (source?.CompositionTarget is null)
        {
            return false;
        }

        // Mica came with Windows 11 22H2.
        var useGlass = ThemeManager.IsTransparent && Environment.OSVersion.Version.Build >= 22621;
        source.CompositionTarget.BackgroundColor = useGlass ? Colors.Transparent : SystemColors.WindowColor;
        Set(handle, UseDarkFrame, ThemeManager.Current == ThemeKind.Dark ? 1 : 0);
        Set(handle, CornerPreference, RoundCorners);
        Set(handle, SystemBackdrop, useGlass ? BackdropMica : BackdropNone);
        return useGlass;
    }

    /// <summary>Takes away the buttons Windows draws in the frame, because the window has its own on top of them.</summary>
    public static void RemoveSystemButtons(nint handle)
    {
        const int Style = -16;
        const nint SystemMenu = 0x00080000;
        SetWindowLongPtrW(handle, Style, GetWindowLongPtrW(handle, Style) & ~SystemMenu);
    }

    /// <summary>How far a maximized window reaches outside the screen on each side.</summary>
    public static Thickness MaximizedOverhang(Window window)
    {
        const int FrameWidth = 32;
        const int PaddedBorder = 92;
        var dpi = VisualTreeHelper.GetDpi(window);
        var system = (uint)Math.Round(dpi.PixelsPerInchX);
        return new Thickness((GetSystemMetricsForDpi(FrameWidth, system) + GetSystemMetricsForDpi(PaddedBorder, system)) / dpi.DpiScaleX);
    }

    private static void Set(nint handle, int attribute, int value) => _ = DwmSetWindowAttribute(handle, attribute, in value, sizeof(int));

    [LibraryImport("user32.dll")]
    private static partial int GetSystemMetricsForDpi(int index, uint dpi);

    [LibraryImport("user32.dll")]
    private static partial nint GetWindowLongPtrW(nint window, int index);

    [LibraryImport("user32.dll")]
    private static partial nint SetWindowLongPtrW(nint window, int index, nint value);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(nint window, int attribute, in int value, int size);
}

/// <summary>
/// Tells Windows where the maximize button is, so the snap menu opens under it. Windows then takes the mouse on the
/// button, and hover and click have to be handled here.
/// </summary>
internal sealed class CaptionHit(Window window, System.Windows.Controls.Button maximize)
{
    private const int HitTest = 0x0084;
    private const int MouseMove = 0x00A0;
    private const int ButtonDown = 0x00A1;
    private const int ButtonUp = 0x00A2;
    private const int MouseLeave = 0x02A2;
    private const int MaximizeButton = 9;
    private bool _isDown;

    public nint Hook(nint handle, int message, nint wParam, nint lParam, ref bool handled)
    {
        switch (message)
        {
            case HitTest when IsOverButton(lParam):
                maximize.Tag = "over";
                handled = true;
                return MaximizeButton;
            case HitTest or MouseLeave:
                maximize.Tag = null;
                _isDown = false;
                break;
            case MouseMove when wParam == MaximizeButton:
                maximize.Tag = "over";
                break;
            case ButtonDown when wParam == MaximizeButton:
                _isDown = true;
                handled = true;
                break;
            case ButtonUp when wParam == MaximizeButton && _isDown:
                _isDown = false;
                maximize.Tag = null;
                window.WindowState = window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
                handled = true;
                break;
        }

        return 0;
    }

    private bool IsOverButton(nint lParam)
    {
        if (!maximize.IsVisible)
        {
            return false;
        }

        // Two signed 16-bit numbers: a screen to the left of the first one has negative coordinates.
        var place = maximize.PointFromScreen(new Point(unchecked((short)(lParam.ToInt64() & 0xFFFF)), unchecked((short)((lParam.ToInt64() >> 16) & 0xFFFF))));
        return place.X >= 0 && place.Y >= 0 && place.X < maximize.ActualWidth && place.Y < maximize.ActualHeight;
    }
}

internal static partial class ForegroundWindow
{
    public static void Bring(nint handle) => SetForegroundWindow(handle);

    /// <summary>Lets the first instance of the program come to the front when a second start hands over to it.</summary>
    public static void AllowFor(uint processId) => AllowSetForegroundWindow(processId);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetForegroundWindow(nint window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AllowSetForegroundWindow(uint processId);
}
