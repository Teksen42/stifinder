using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Stifinder.Core.Tidy;

/// <summary>Two questions only Windows can answer. Neither reads the file, so neither makes OneDrive download it.</summary>
internal static partial class NativeFiles
{
    private const uint DeleteAccess = 0x00010000;
    private const uint ShareEverything = 7;
    private const uint OpenExisting = 3;
    private const uint BackupSemantics = 0x02000000; // Needed to open a folder.
    private const uint OpenReparsePoint = 0x00200000;
    private const uint OpenNoRecall = 0x00100000;

    /// <summary>
    /// True when the file can be moved right now. It asks for the right to rename and shares everything, so it finds
    /// the files a program holds on to without getting in the way of that program.
    /// </summary>
    public static bool CanBeMoved(string path)
    {
        using var handle = CreateFile(Extended(path), DeleteAccess, ShareEverything, IntPtr.Zero, OpenExisting, OpenReparsePoint | OpenNoRecall, IntPtr.Zero);
        return !handle.IsInvalid;
    }

    /// <summary>Where a file or folder really is, with links and short names (PROGRA~1) resolved. The path itself when Windows cannot say.</summary>
    public static string RealPath(string path)
    {
        using var handle = CreateFile(Extended(path), 0, ShareEverything, IntPtr.Zero, OpenExisting, BackupSemantics | OpenNoRecall, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            return path;
        }

        var buffer = new char[1024];
        var length = GetFinalPathNameByHandle(handle, buffer, (uint)buffer.Length, 0);
        if (length > buffer.Length)
        {
            buffer = new char[length];
            length = GetFinalPathNameByHandle(handle, buffer, (uint)buffer.Length, 0);
        }

        return length == 0 || length > buffer.Length ? path : WithoutPrefix(new string(buffer, 0, (int)length));
    }

    private static string Extended(string path) =>
        path.StartsWith(@"\\?\", StringComparison.Ordinal) ? path :
        path.StartsWith(@"\\", StringComparison.Ordinal) ? @"\\?\UNC\" + path[2..] :
        @"\\?\" + path;

    private static string WithoutPrefix(string path) =>
        path.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase) ? @"\\" + path[8..] :
        path.StartsWith(@"\\?\", StringComparison.Ordinal) ? path[4..] :
        path;

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

    [LibraryImport("kernel32.dll", EntryPoint = "GetFinalPathNameByHandleW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint GetFinalPathNameByHandle(SafeFileHandle handle, [Out] char[] path, uint length, uint flags);
}
