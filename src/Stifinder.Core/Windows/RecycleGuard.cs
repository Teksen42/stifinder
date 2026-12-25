using System.IO.Enumeration;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Stifinder.Core.Windows;

/// <summary>What Windows has been told about the Recycle Bin on one drive.</summary>
/// <param name="Type">Only drives of the type Fixed have a bin.</param>
/// <param name="IsDisabled">The user or an administrator has chosen that files are deleted at once.</param>
/// <param name="MaxBytes">The largest item the bin takes.</param>
internal sealed partial record RecycleBinInfo(DriveType Type, bool IsDisabled, long MaxBytes)
{
    private const string Settings = @"Software\Microsoft\Windows\CurrentVersion\Explorer\BitBucket\Volume\";
    private const string Policies = @"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer";

    public static RecycleBinInfo For(string path)
    {
        if (path.StartsWith(@"\\", StringComparison.Ordinal) && !path.StartsWith(@"\\?\", StringComparison.Ordinal))
        {
            return new(DriveType.Network, false, 0);
        }

        if (LeavesItsDrive(path, folder => new DirectoryInfo(folder).ResolveLinkTarget(returnFinalTarget: false)?.FullName))
        {
            return new(DriveType.Unknown, false, 0);
        }

        // A drive can also be mounted in a folder, so the letter is not enough.
        var mount = new char[path.Length + 2];
        var volume = new char[64];
        if (!GetVolumePathName(path, mount, mount.Length))
        {
            return new(DriveType.Unknown, false, 0);
        }

        var root = Text(mount);
        var type = (DriveType)GetDriveType(root);

        // Fails for a drive letter made with subst, which has no bin of its own.
        if (type != DriveType.Fixed || !GetVolumeNameForVolumeMountPoint(root, volume, volume.Length))
        {
            return new(type == DriveType.Fixed ? DriveType.Unknown : type, false, 0);
        }

        // \\?\Volume{guid}\ is {guid} in the registry.
        var id = Text(volume)[@"\\?\Volume".Length..].TrimEnd('\\');
        using var settings = Registry.CurrentUser.OpenSubKey(Settings + id);
        var disabled = settings?.GetValue("NukeOnDelete") is 1 || HasPolicy(Registry.CurrentUser) || HasPolicy(Registry.LocalMachine);

        // Windows writes the size when the bin is first used. Until then it is 5-10 % of the drive, so 5 % is safe.
        var maxBytes = settings?.GetValue("MaxCapacity") is int megabytes
            ? (uint)megabytes * 1024L * 1024
            : new DriveInfo(root).TotalSize / 20;
        return new(type, disabled, maxBytes);
    }

    /// <summary>True when a folder above the item is a link to another drive.</summary>
    /// <param name="path">The item. Being a link itself does not count, because then the link is what is recycled.</param>
    /// <param name="linkTarget">Where a folder leads, or null when it is an ordinary folder.</param>
    internal static bool LeavesItsDrive(string path, Func<string, string?> linkTarget)
    {
        return Leaves(path, 0);

        bool Leaves(string item, int depth)
        {
            // Windows gives up after 63 links too. By then they go round in circles.
            if (depth > 63)
            {
                return true;
            }

            for (var folder = Path.GetDirectoryName(item); folder is not null; folder = Path.GetDirectoryName(folder))
            {
                if (linkTarget(folder) is { } target)
                {
                    return !string.Equals(Path.GetPathRoot(target), Path.GetPathRoot(path), StringComparison.OrdinalIgnoreCase)
                        || Leaves(Path.Combine(target, "x"), depth + 1);
                }
            }

            return false;
        }
    }

    private static bool HasPolicy(RegistryKey root)
    {
        using var policies = root.OpenSubKey(Policies);
        return policies?.GetValue("NoRecycleFiles") is 1;
    }

    private static string Text(char[] buffer) => new(buffer, 0, Array.IndexOf(buffer, '\0'));

    [LibraryImport("kernel32.dll", EntryPoint = "GetVolumePathNameW", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetVolumePathName(string path, [Out] char[] mount, int length);

    [LibraryImport("kernel32.dll", EntryPoint = "GetVolumeNameForVolumeMountPointW", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetVolumeNameForVolumeMountPoint(string mount, [Out] char[] volume, int length);

    [LibraryImport("kernel32.dll", EntryPoint = "GetDriveTypeW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint GetDriveType(string root);
}

/// <summary>
/// Says no before Windows is asked, in the cases where Windows would delete for good instead of using the bin. This is
/// the lock that matters: asked in advance, Windows says "will be recycled" even about a file larger than the bin.
/// The listener in <see cref="ShellFileOperation"/> is the second lock.
/// </summary>
internal sealed class RecycleGuard(Func<string, RecycleBinInfo> binFor, Func<FileAttributes, bool> isOnlineOnly)
{
    // The bin still lives by the old limit of 260 characters, and Windows offers to delete what does not fit.
    private const int LongestPath = 259;

    public RecycleGuard()
        : this(RecycleBinInfo.For, CloudFiles.IsOnlineOnly)
    {
    }

    /// <summary>Why the item cannot be recycled, in Danish, or null when it can.</summary>
    public string? Refusal(string path)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if (Path.GetDirectoryName(full) is null)
        {
            return "Et helt drev kan ikke lægges i papirkurven.";
        }

        var name = $"\"{Path.GetFileName(full)}\"";
        if ((full + Path.DirectorySeparatorChar).Contains(@"\$Recycle.Bin\", StringComparison.OrdinalIgnoreCase))
        {
            return $"{name} ligger allerede i papirkurven.";
        }

        var bin = binFor(full);
        if (bin.Type != DriveType.Fixed)
        {
            var place = bin.Type switch
            {
                DriveType.Network => "et netværksdrev",
                DriveType.Removable => "et USB-stik eller et hukommelseskort",
                _ => "et drev, hvor papirkurven ikke kan bruges,",
            };
            return $"{name} ligger på {place} og ville blive slettet for altid. Den er ikke rørt.";
        }

        if (bin.IsDisabled)
        {
            return $"Papirkurven er slået fra på drevet, så {name} ville blive slettet for altid. Den er ikke rørt.";
        }

        try
        {
            return Contents(full, name, bin.MaxBytes);
        }
        catch (UnauthorizedAccessException)
        {
            return $"Stifinder må ikke se alt i {name} og kan derfor ikke love, at det hele kommer i papirkurven. Den er ikke rørt.";
        }
    }

    private string? Contents(string full, string name, long maxBytes)
    {
        FileSystemInfo item = Directory.Exists(full) ? new DirectoryInfo(full) : new FileInfo(full);
        if (isOnlineOnly(item.Attributes) && item is FileInfo)
        {
            return $"{name} ligger kun i OneDrive og ikke på computeren, så den kan ikke komme i papirkurven. Den er ikke rørt.";
        }

        var tooLong = $"{name} har for lange navne til papirkurven og ville blive slettet for altid. Den er ikke rørt.";
        var tooLarge = $"{name} er for stor til papirkurven og ville blive slettet for altid. Den er ikke rørt.";
        if (full.Length > LongestPath)
        {
            return tooLong;
        }

        // For a link it is the link that goes in the bin, and not what it points at.
        if (item.LinkTarget is not null)
        {
            return null;
        }

        if (item is FileInfo file)
        {
            return file.Length > maxBytes ? tooLarge : null;
        }

        var total = 0L;
        foreach (var (length, pathLength, attributes) in Below(full))
        {
            total += length;
            if (isOnlineOnly(attributes))
            {
                return $"{name} har filer, der kun ligger i OneDrive og ikke på computeren, så den kan ikke komme i papirkurven. Den er ikke rørt.";
            }

            if (pathLength > LongestPath)
            {
                return tooLong;
            }

            if (total > maxBytes)
            {
                return tooLarge;
            }
        }

        return null;
    }

    private static FileSystemEnumerable<(long Length, int PathLength, FileAttributes Attributes)> Below(string folder) =>
        new(
            folder,
            (ref FileSystemEntry entry) => (entry.IsDirectory ? 0 : entry.Length, entry.Directory.Length + 1 + entry.FileName.Length, entry.Attributes),
            new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0, IgnoreInaccessible = false })
        {
            ShouldRecursePredicate = (ref FileSystemEntry entry) =>
                !entry.Attributes.HasFlag(FileAttributes.ReparsePoint) || new DirectoryInfo(entry.ToFullPath()).LinkTarget is null,
        };
}
