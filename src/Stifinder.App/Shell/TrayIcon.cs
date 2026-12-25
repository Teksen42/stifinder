using System.Runtime.InteropServices;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Stifinder.App.Platform;
using static Stifinder.Core.Text.Speech;

namespace Stifinder.App.Shell;

/// <summary>The icon by the clock. Straight on the Windows API, so WinForms does not have to come along.</summary>
internal sealed partial class TrayIcon : IDisposable
{
    private const int Callback = 0x8001;
    private const uint Add = 0;
    private const uint Delete = 2;
    private const uint SetVersion = 4;
    private const uint HasMessage = 1;
    private const uint HasIcon = 2;
    private const uint HasTip = 4;
    private const uint ShowTip = 0x80;
    private const int ContextMenuMessage = 0x007B;
    private const int Select = 0x0400;
    private const int KeySelect = 0x0401;
    private readonly MessageWindow _window;
    private readonly int _taskbarCreated = (int)RegisterWindowMessageW("TaskbarCreated");
    private readonly string _tip;
    private readonly nint _icon;
    private ContextMenu? _menu;

    public TrayIcon(MessageWindow window, string tip)
    {
        _window = window;
        _tip = tip;
        _window.AddHook(Hook);
        _icon = LoadOwnIcon();
        Show();
    }

    public event EventHandler? Opened;

    public event EventHandler? ExitChosen;

    /// <summary>False when Windows has no taskbar to put the icon on.</summary>
    public bool IsShown { get; private set; }

    public void Dispose()
    {
        var data = Data();
        Shell_NotifyIconW(Delete, ref data);
        if (_icon != 0)
        {
            DestroyIcon(_icon);
        }
    }

    private void Show()
    {
        var data = Data();
        IsShown = Shell_NotifyIconW(Add, ref data);
        Shell_NotifyIconW(SetVersion, ref data);
    }

    private nint Hook(nint window, int message, nint wParam, nint lParam, ref bool handled)
    {
        // Windows' Explorer has been restarted and has forgotten all icons.
        if (message == _taskbarCreated)
        {
            Show();
            return 0;
        }

        if (message != Callback)
        {
            return 0;
        }

        handled = true;
        switch ((int)(lParam.ToInt64() & 0xFFFF))
        {
            case Select or KeySelect:
                Opened?.Invoke(this, EventArgs.Empty);
                break;
            case ContextMenuMessage:
                OpenMenu();
                break;
        }

        return 0;
    }

    private void OpenMenu()
    {
        if (_menu is null)
        {
            var open = new MenuItem { Header = Say("Åbn Stifinder", "Open Stifinder") };
            open.Click += (_, _) => Opened?.Invoke(this, EventArgs.Empty);
            var exit = new MenuItem { Header = Say("Afslut", "Quit") };
            exit.Click += (_, _) => ExitChosen?.Invoke(this, EventArgs.Empty);
            _menu = new ContextMenu { Placement = PlacementMode.MousePoint, Items = { open, exit } };
        }

        // Without a window in front, the menu would not close when the user clicks somewhere else.
        ForegroundWindow.Bring(_window.Handle);
        _menu.IsOpen = true;
    }

    private unsafe NotifyIconData Data()
    {
        var data = new NotifyIconData
        {
            Size = (uint)sizeof(NotifyIconData),
            Window = _window.Handle,
            Id = 1,
            Flags = HasMessage | HasIcon | HasTip | ShowTip,
            CallbackMessage = Callback,
            Icon = _icon,
            Version = 4,
        };
        _tip.AsSpan().CopyTo(new Span<char>(data.Tip, 127));
        return data;
    }

    /// <summary>The icon is in the program file itself. The size follows the scaling of the taskbar.</summary>
    private static nint LoadOwnIcon()
    {
        const int SmallIconWidth = 49;
        var size = GetSystemMetricsForDpi(SmallIconWidth, GetDpiForSystem());
        nint[] icons = [0];
        return ExtractIconExSized(Environment.ProcessPath!, size, icons) ? icons[0] : 0;
    }

    private static bool ExtractIconExSized(string path, int size, nint[] icons) => PrivateExtractIconsW(path, 0, size, size, icons, 0, 1, 0) == 1;

    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct NotifyIconData
    {
        public uint Size;
        public nint Window;
        public uint Id;
        public uint Flags;
        public uint CallbackMessage;
        public nint Icon;
        public fixed char Tip[128];
        public uint State;
        public uint StateMask;
        public fixed char Info[256];
        public uint Version;
        public fixed char InfoTitle[64];
        public uint InfoFlags;
        public Guid Item;
        public nint BalloonIcon;
    }

    [LibraryImport("shell32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool Shell_NotifyIconW(uint message, ref NotifyIconData data);

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint RegisterWindowMessageW(string name);

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint PrivateExtractIconsW(string file, int index, int width, int height, [Out] nint[] icons, nint ids, uint count, uint flags);

    [LibraryImport("user32.dll")]
    private static partial int GetSystemMetricsForDpi(int index, uint dpi);

    [LibraryImport("user32.dll")]
    private static partial uint GetDpiForSystem();

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyIcon(nint icon);
}
