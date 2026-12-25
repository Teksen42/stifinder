using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace Stifinder.App.Platform;

/// <summary>
/// Says whether Windows may be asked for the icon of a shortcut.
/// <para>
/// A shortcut (.lnk or .url) names the file its icon is in. When that file is on another computer, Windows goes there to
/// fetch it, and logs on with the user's name and a hash of the password on the way. Somebody who gets such a file into
/// a folder we show (a zip file, a shared OneDrive folder) could collect that hash just by having the file listed. So a
/// shortcut is read first, without following it, and gets the ordinary icon unless everything it points to is here.
/// </para>
/// </summary>
internal static class ShortcutIcon
{
    private const int LongestPath = 1024;
    private const int LargestWebShortcut = 64 * 1024;
    private const int RawPath = 0x4; // SLGP_RAWPATH: the path as it is written, with nothing looked up

    /// <summary>False for a shortcut whose icon or target is anywhere else than on this computer, and for one that cannot be read.</summary>
    public static bool MayAskWindows(string path)
    {
        var extension = Path.GetExtension(path);
        try
        {
            return extension.Equals(".lnk", StringComparison.OrdinalIgnoreCase) ? IsLocalLink(path)
                : !extension.Equals(".url", StringComparison.OrdinalIgnoreCase) || IsLocalWebShortcut(path);
        }
        catch (Exception e) when (e is COMException or IOException or UnauthorizedAccessException or ArgumentException or InvalidCastException)
        {
            return false;
        }
    }

    /// <summary>True for a full path on a drive of this computer. Variables such as %SystemRoot% are filled in first.</summary>
    internal static bool IsOnThisComputer(string place)
    {
        var path = Environment.ExpandEnvironmentVariables(place.Trim().Trim('"'));

        // A letter, a colon and a separator. Everything that begins with two separators is another computer or a device.
        if (path.Length < 3 || !char.IsAsciiLetter(path[0]) || path[1] != ':' || path[2] is not ('\\' or '/'))
        {
            return false;
        }

        try
        {
            return new DriveInfo(path[..3]).DriveType is not (DriveType.Network or DriveType.NoRootDirectory or DriveType.Unknown);
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    /// <summary>Makes a shortcut. Only the tests use it, to have something to look at.</summary>
    internal static void Write(string path, string target, string? iconFile)
    {
        var link = (IShellLinkW)(object)new ShellLink();
        try
        {
            link.SetPath(target);
            if (iconFile is not null)
            {
                link.SetIconLocation(iconFile, 0);
            }

            ((IPersistFile)link).Save(path, true);
        }
        finally
        {
            Marshal.FinalReleaseComObject(link);
        }
    }

    private static bool IsLocalLink(string path)
    {
        var link = (IShellLinkW)(object)new ShellLink();
        try
        {
            ((IPersistFile)link).Load(path, 0); // reads the file and looks nothing up
            var text = new StringBuilder(LongestPath);
            link.GetIconLocation(text, text.Capacity, out _);
            var icon = text.ToString();
            text.Clear();
            link.GetPath(text, text.Capacity, IntPtr.Zero, RawPath);
            var target = text.ToString();

            // Without an icon of its own the shortcut shows the icon of what it points to, so that has to be here as well.
            // A shortcut with no path at all points to something that is not a file, and that can be anywhere.
            return target.Length > 0 && IsOnThisComputer(target) && (icon.Length == 0 || IsOnThisComputer(icon));
        }
        finally
        {
            Marshal.FinalReleaseComObject(link);
        }
    }

    private static bool IsLocalWebShortcut(string path)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (file.Length > LargestWebShortcut)
        {
            return false;
        }

        var content = new byte[file.Length];
        file.ReadExactly(content);

        // Windows reads these files both as one and as two bytes a letter.
        var text = content.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xFF, 0xFE]) || (content.Length > 1 && content[1] == 0)
            ? Encoding.Unicode.GetString(content)
            : Encoding.Latin1.GetString(content);
        foreach (var raw in text.Split('\n', '\r'))
        {
            var line = raw.Trim().TrimStart('\uFEFF');
            var equals = line.IndexOf('=', StringComparison.Ordinal);
            if (equals < 0)
            {
                continue;
            }

            var name = line[..equals].Trim();
            var value = line[(equals + 1)..].Trim();
            if (name.Equals("IconFile", StringComparison.OrdinalIgnoreCase) && !IsOnThisComputer(value))
            {
                return false;
            }

            // A shortcut to a file can show the icon of that file. A shortcut to a web page shows the browser's.
            if (name.Equals("URL", StringComparison.OrdinalIgnoreCase) &&
                !value.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !value.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return true;
    }

    [ComImport]
    [Guid("00021401-0000-0000-C000-000000000046")]
    private sealed class ShellLink;

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("000214F9-0000-0000-C000-000000000046")]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int size, IntPtr findData, int flags);

        void GetIDList(out IntPtr list);

        void SetIDList(IntPtr list);

        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder name, int size);

        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);

        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder folder, int size);

        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string folder);

        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder arguments, int size);

        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string arguments);

        void GetHotkey(out short hotkey);

        void SetHotkey(short hotkey);

        void GetShowCmd(out int show);

        void SetShowCmd(int show);

        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int size, out int index);

        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int index);

        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, int reserved);

        void Resolve(IntPtr window, int flags);

        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
    }
}
