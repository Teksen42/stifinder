using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Stifinder.Core.Indexing;

internal static class ReparseTag
{
    // "Name surrogate": the entry stands for another place. Set for junctions and symbolic links, not for OneDrive.
    private const uint NameSurrogate = 0x20000000;

    public static bool IsLink(uint tag) => (tag & NameSurrogate) != 0;
}

/// <summary>What Windows says about one file or folder, read from the folder it lies in and without opening it.</summary>
internal readonly record struct FileFacts(string Name, FileAttributes Attributes, uint ReparseTag, long Size, DateTime ModifiedUtc, DateTime CreatedUtc);

internal static partial class NativeFiles
{
    private const uint GenericRead = 0x80000000;
    private const uint OpenExisting = 3;
    private const uint OpenNoRecall = 0x00100000;

    /// <summary>Null when nothing is there, or Windows will not say.</summary>
    public static unsafe FileFacts? Facts(string path)
    {
        if (path.AsSpan().ContainsAny('*', '?') || path.Length < 4)
        {
            return null; // the function below would take it as a pattern, or it is the root of a drive
        }

        FindData data;
        using var handle = FindFirstFileEx(Extended(path), infoLevel: 1, &data, searchOperation: 0, IntPtr.Zero, flags: 0);
        if (handle.IsInvalid)
        {
            return null;
        }

        return new FileFacts(
            new string(data.FileName),
            (FileAttributes)data.Attributes,
            (data.Attributes & (uint)FileAttributes.ReparsePoint) != 0 ? data.ReparseTag : 0,
            ((long)data.SizeHigh << 32) | data.SizeLow,
            FromFileTime(data.Modified),
            FromFileTime(data.Created));
    }

    public static SafeFileHandle OpenWithoutRecall(string path)
    {
        var handle = CreateFile(Extended(path), GenericRead, FileShare.ReadWrite | FileShare.Delete, IntPtr.Zero, OpenExisting, OpenNoRecall, IntPtr.Zero);
        if (!handle.IsInvalid)
        {
            return handle;
        }

        var error = Marshal.GetLastPInvokeError();
        handle.Dispose();
        throw error switch
        {
            2 or 3 => new FileNotFoundException(),
            5 => new UnauthorizedAccessException(),
            _ => new IOException(new Win32Exception(error).Message, unchecked((int)0x80070000) | error),
        };
    }

    /// <summary>Lifts the limit of 260 characters.</summary>
    private static string Extended(string path) =>
        path.StartsWith(@"\\?\", StringComparison.Ordinal) ? path
        : path.StartsWith(@"\\", StringComparison.Ordinal) ? @"\\?\UNC\" + path[2..]
        : @"\\?\" + path;

    private static DateTime FromFileTime(long time)
    {
        try
        {
            return DateTime.FromFileTimeUtc(time);
        }
        catch (ArgumentOutOfRangeException)
        {
            return DateTime.UnixEpoch;
        }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private unsafe struct FindData
    {
        public uint Attributes;
        public long Created;
        public long Accessed;
        public long Modified;
        public uint SizeHigh;
        public uint SizeLow;
        public uint ReparseTag;
        public uint Reserved;
        public fixed char FileName[260];
        public fixed char ShortName[14];
    }

    private sealed class FindHandle() : SafeHandleZeroOrMinusOneIsInvalid(ownsHandle: true)
    {
        protected override bool ReleaseHandle() => FindClose(handle);
    }

    [LibraryImport("kernel32.dll", EntryPoint = "FindFirstFileExW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static unsafe partial FindHandle FindFirstFileEx(string name, int infoLevel, FindData* data, int searchOperation, IntPtr filter, uint flags);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool FindClose(IntPtr handle);

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial SafeFileHandle CreateFile(string name, uint access, FileShare share, IntPtr security, uint disposition, uint flags, IntPtr template);
}
