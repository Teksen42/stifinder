using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Stifinder.Core.Model;
using Stifinder.Core.Windows;
using static Stifinder.Core.Text.Speech;

namespace Stifinder.Preview.Files;

internal sealed partial class DiskFiles : IPreviewFiles
{
    private const uint GenericRead = 0x80000000;
    private const uint OpenExisting = 3;
    private const uint BackupSequentialScan = 0x08000000;

    // Asks for the data that is here and no more: the second lock on the door after the attribute check.
    private const uint OpenNoRecall = 0x00100000;

    public PreviewItem? Look(string path)
    {
        if (!IsOrdinaryPath(path))
        {
            return null;
        }

        try
        {
            FileSystemInfo info = new FileInfo(path);
            var attributes = info.Attributes;
            if ((int)attributes == -1)
            {
                return null;
            }

            var isFolder = attributes.HasFlag(FileAttributes.Directory);
            var trimmed = System.IO.Path.TrimEndingDirectorySeparator(path);
            var name = System.IO.Path.GetFileName(trimmed);
            var extension = isFolder ? "" : System.IO.Path.GetExtension(trimmed).TrimStart('.').ToLowerInvariant();
            return new PreviewItem(
                trimmed,
                name.Length == 0 ? trimmed : name,
                System.IO.Path.GetDirectoryName(trimmed) ?? trimmed,
                extension,
                isFolder ? FileKind.Folder : FileKinds.FromExtension(extension),
                isFolder ? 0 : ((FileInfo)info).Length,
                info.LastWriteTime,
                info.CreationTime,
                CloudFiles.IsCloudOnly(attributes));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    public Stream OpenRead(string path)
    {
        // Asked again here, because OneDrive can free up the space between the first look and now.
        if (CloudFiles.IsCloudOnly(File.GetAttributes(path)))
        {
            throw new CloudOnlyException();
        }

        var handle = CreateFile(
            ToExtended(path),
            GenericRead,
            FileShare.ReadWrite | FileShare.Delete,
            0,
            OpenExisting,
            BackupSequentialScan | OpenNoRecall,
            0);
        if (!handle.IsInvalid)
        {
            // The handle knows what a shortcut ends at, where the path only knows the shortcut itself.
            if (CloudFiles.IsCloudOnly(File.GetAttributes(handle)))
            {
                handle.Dispose();
                throw new CloudOnlyException();
            }

            return new FileStream(handle, FileAccess.Read, bufferSize: 64 * 1024);
        }

        var error = Marshal.GetLastPInvokeError();
        handle.Dispose();
        const int accessDenied = 5;
        throw error == accessDenied
            ? new UnauthorizedAccessException(Say("Der er ikke adgang til filen.", "There is no access to the file."))
            : new IOException(Say("Filen kan ikke åbnes.", "The file cannot be opened."), new Win32Exception(error));
    }

    /// <summary>Devices, pipes and relative paths are left alone: reading from them can hang or do something.</summary>
    private static bool IsOrdinaryPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Contains('\0', StringComparison.Ordinal) || !System.IO.Path.IsPathFullyQualified(path))
        {
            return false;
        }

        var isDevicePath = path.StartsWith(@"\\.\", StringComparison.Ordinal) || path.StartsWith(@"\\?\", StringComparison.Ordinal);
        return !isDevicePath || (path.StartsWith(@"\\?\", StringComparison.Ordinal) && path.Length > 6 && char.IsAsciiLetter(path[4]) && path[5] == ':');
    }

    private static string ToExtended(string path)
    {
        var full = System.IO.Path.GetFullPath(path);
        if (full.Length < 240 || full.StartsWith(@"\\?\", StringComparison.Ordinal))
        {
            return full;
        }

        return full.StartsWith(@"\\", StringComparison.Ordinal) ? @"\\?\UNC\" + full[2..] : @"\\?\" + full;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial SafeFileHandle CreateFile(
        string name,
        uint access,
        FileShare share,
        nint security,
        uint creation,
        uint flags,
        nint template);
}
