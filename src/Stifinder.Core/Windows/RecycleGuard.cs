using System.Globalization;
using System.IO.Enumeration;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Stifinder.Core.Windows;

/// <summary>What Windows has been told about the Recycle Bin on one drive.</summary>
/// <param name="Type">Only drives of the type Fixed have a bin.</param>
/// <param name="IsDisabled">The user or an administrator has chosen that files are deleted at once.</param>
/// <param name="MaxBytes">How much the bin holds. When it is full, Windows deletes the oldest in it for good.</param>
/// <param name="Root">The root of the drive, which has one bin.</param>
internal sealed partial record RecycleBinInfo(DriveType Type, bool IsDisabled, long MaxBytes, string Root = "")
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
        return new(type, disabled, maxBytes, root);
    }

    /// <summary>How much lies in the bin now. 0 when Windows does not know, which is how it answers about a bin never used.</summary>
    public static long UsedBytes(string root)
    {
        var info = new BinContent { Size = Marshal.SizeOf<BinContent>() };
        return SHQueryRecycleBin(root, ref info) < 0 ? 0 : info.Bytes;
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

    [LibraryImport("shell32.dll", EntryPoint = "SHQueryRecycleBinW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int SHQueryRecycleBin(string root, ref BinContent content);

    [StructLayout(LayoutKind.Sequential)]
    private struct BinContent
    {
        public int Size;
        public long Bytes;
        public long Items;
    }
}

/// <summary>
/// Says no before Windows is asked, in the cases where Windows would delete for good instead of using the bin. This is
/// the lock that matters: asked in advance, Windows says "will be recycled" even about a file larger than the bin.
/// The listener in <see cref="ShellFileOperation"/> is the second lock.
///
/// It also says no when the bin has no room for all of it. Windows would make room by deleting the oldest things in the
/// bin for good, and those can be the first of the things just put there.
/// </summary>
internal sealed class RecycleGuard(
    Func<string, RecycleBinInfo> binFor,
    Func<FileAttributes, bool> isOnlineOnly,
    Func<string, long> usedBytes,
    TimeProvider? time = null)
{
    // The tidying recycles one file at a time, and Windows takes a moment to count what is in the bin.
    private static readonly TimeSpan Remembered = TimeSpan.FromSeconds(10);
    private static readonly CultureInfo Danish = CultureInfo.GetCultureInfo("da-DK");

    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly Lock _gate = new();
    private readonly Dictionary<string, (long Bytes, DateTimeOffset Asked)> _used = new(StringComparer.OrdinalIgnoreCase);

    // The bin still lives by the old limit of 260 characters, and Windows offers to delete what does not fit.
    private const int LongestPath = 259;

    public RecycleGuard()
        : this(RecycleBinInfo.For, CloudFiles.IsOnlineOnly, RecycleBinInfo.UsedBytes)
    {
    }

    /// <summary>Why the items cannot be recycled together, in Danish, or null when they can. One bad item stops them all.</summary>
    public string? Refusal(IReadOnlyList<string> paths)
    {
        var bins = new Dictionary<string, (long Room, long Bytes)>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in paths)
        {
            if (Refusal(path, out var bin, out var bytes) is { } reason)
            {
                return reason;
            }

            bins[bin!.Root] = (bin.MaxBytes, bins.GetValueOrDefault(bin.Root).Bytes + bytes);
        }

        lock (_gate)
        {
            foreach (var (root, (room, bytes)) in bins)
            {
                if (bytes > room)
                {
                    return $"Tingene fylder {Size(bytes)} tilsammen, og papirkurven kan kun rumme {Size(room)}, så de første ville blive slettet for altid. Intet er rørt. Tag færre ad gangen, og tøm papirkurven ind imellem.";
                }

                var free = Math.Max(0, room - Used(root));
                if (bytes > free)
                {
                    var what = paths.Count == 1 ? $"\"{Path.GetFileName(Path.TrimEndingDirectorySeparator(paths[0]))}\" fylder" : "tingene fylder";
                    return $"Papirkurven er for fuld. Der er plads til {Size(free)} mere, og {what} {Size(bytes)}, så Windows ville slette noget af det, der ligger i den, for altid. Intet er rørt. Tøm papirkurven, og prøv igen.";
                }
            }

            // They are on their way in now. If they do not get there, the bin is counted again in a moment.
            foreach (var (root, (_, bytes)) in bins)
            {
                _used[root] = (_used[root].Bytes + bytes, _used[root].Asked);
            }
        }

        return null;
    }

    private long Used(string root)
    {
        var now = _time.GetUtcNow();
        if (!_used.TryGetValue(root, out var known) || now - known.Asked > Remembered)
        {
            known = (usedBytes(root), now);
            _used[root] = known;
        }

        return known.Bytes;
    }

    private static string Size(long bytes)
    {
        string[] units = ["byte", "KB", "MB", "GB", "TB"];
        var number = (double)bytes;
        var unit = 0;
        for (; number >= 1024 && unit < units.Length - 1; unit++)
        {
            number /= 1024;
        }

        return string.Create(Danish, $"{number:0.#} {units[unit]}");
    }

    private string? Refusal(string path, out RecycleBinInfo? bin, out long bytes)
    {
        bin = null;
        bytes = 0;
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

        bin = binFor(full);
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
            return Contents(full, name, bin.MaxBytes, out bytes);
        }
        catch (UnauthorizedAccessException)
        {
            return $"Stifinder må ikke se alt i {name} og kan derfor ikke love, at det hele kommer i papirkurven. Den er ikke rørt.";
        }
    }

    private string? Contents(string full, string name, long maxBytes, out long total)
    {
        total = 0;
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
            total = file.Length;
            return total > maxBytes ? tooLarge : null;
        }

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
