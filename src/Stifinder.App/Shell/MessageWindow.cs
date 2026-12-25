using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace Stifinder.App.Shell;

/// <summary>An invisible window that gets the messages for the hotkey and the tray icon, also while the real window is hidden.</summary>
internal sealed class MessageWindow : IDisposable
{
    private readonly HwndSource _source = new(new HwndSourceParameters("Stifinder beskeder") { Width = 0, Height = 0, WindowStyle = unchecked((int)0x80000000), ExtendedWindowStyle = 0x80 });

    public nint Handle => _source.Handle;

    public void AddHook(HwndSourceHook hook) => _source.AddHook(hook);

    public void Dispose() => _source.Dispose();
}

/// <summary>One key combination that works in the whole of Windows.</summary>
internal sealed partial class GlobalHotkey : IDisposable
{
    private const int HotkeyMessage = 0x0312;
    private const uint NoRepeat = 0x4000;
    private readonly MessageWindow _window;
    private int _id = 1;

    public GlobalHotkey(MessageWindow window)
    {
        _window = window;
        _window.AddHook(Hook);
    }

    public event EventHandler? Pressed;

    /// <summary>The combination in use, or null when there is none.</summary>
    public string? Active { get; private set; }

    /// <summary>Takes the new combination before letting go of the old one, so a combination that is taken changes nothing.</summary>
    public bool TryUse(string gesture)
    {
        if (gesture == Active)
        {
            return true;
        }

        if (HotkeyGesture.Parse(gesture) is not { } keys || !RegisterHotKey(_window.Handle, _id + 1, keys.Modifiers | NoRepeat, keys.Key))
        {
            return false;
        }

        if (Active is not null)
        {
            UnregisterHotKey(_window.Handle, _id);
        }

        _id++;
        Active = gesture;
        return true;
    }

    public void Dispose()
    {
        if (Active is not null)
        {
            UnregisterHotKey(_window.Handle, _id);
            Active = null;
        }
    }

    private nint Hook(nint window, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message == HotkeyMessage && wParam == _id)
        {
            handled = true;
            Pressed?.Invoke(this, EventArgs.Empty);
        }

        return 0;
    }

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool RegisterHotKey(nint window, int id, uint modifiers, uint key);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UnregisterHotKey(nint window, int id);
}
