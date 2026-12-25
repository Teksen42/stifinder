using System.IO.Enumeration;
using Stifinder.App.Navigation;

namespace Stifinder.App.Files;

internal sealed class DiskFolderSource : IFolderSource
{
    // OneDrive marks files that are only in the cloud. Asking for the attributes does not download them.
    private const FileAttributes RecallOnDataAccess = (FileAttributes)0x00400000;
    private const FileAttributes RecallOnOpen = (FileAttributes)0x00040000;

    public IReadOnlyList<FolderItem> Read(string folder, CancellationToken cancellationToken = default)
    {
        // FileSystemEnumerable reads names, sizes and times in one go, without opening a single file.
        var options = new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = true, RecurseSubdirectories = false };
        var found = new FileSystemEnumerable<FolderItem>(folder, Transform, options);
        var items = new List<FolderItem>();
        foreach (var item in found)
        {
            cancellationToken.ThrowIfCancellationRequested();
            items.Add(item);
        }

        return items;
    }

    public PathKind Look(string path) =>
        Directory.Exists(path) ? PathKind.Folder : File.Exists(path) ? PathKind.File : PathKind.Missing;

    public IReadOnlyList<DriveItem> Drives()
    {
        var drives = new List<DriveItem>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (drive.IsReady)
                {
                    var letter = drive.Name.TrimEnd('\\');
                    var label = string.IsNullOrWhiteSpace(drive.VolumeLabel) ? (drive.DriveType == DriveType.Removable ? "USB-drev" : "Disk") : drive.VolumeLabel;
                    drives.Add(new($"{label} ({letter})", drive.Name, drive.TotalSize, drive.AvailableFreeSpace));
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // A drive that is on its way out is left off the list.
            }
        }

        return drives;
    }

    public IDisposable Watch(string folder, Action changed) => new Watcher(folder, changed);

    private static FolderItem Transform(ref FileSystemEntry entry) => new(
        entry.ToFullPath(),
        entry.FileName.ToString(),
        entry.IsDirectory,
        entry.IsDirectory ? 0 : entry.Length,
        entry.LastWriteTimeUtc.UtcDateTime,
        IsHidden: (entry.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0,
        IsCloudOnly: (entry.Attributes & (RecallOnDataAccess | RecallOnOpen | FileAttributes.Offline)) != 0);

    private sealed class Watcher : IDisposable
    {
        private readonly FileSystemWatcher? _watcher;

        public Watcher(string folder, Action changed)
        {
            try
            {
                _watcher = new FileSystemWatcher(folder)
                {
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.Attributes,
                };
                _watcher.Created += (_, _) => changed();
                _watcher.Deleted += (_, _) => changed();
                _watcher.Renamed += (_, _) => changed();
                _watcher.Changed += (_, _) => changed();
                _watcher.Error += (_, _) => changed();
                _watcher.EnableRaisingEvents = true;
            }
            catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException)
            {
                // Some network folders cannot be watched. F5 still works there.
                _watcher?.Dispose();
                _watcher = null;
            }
        }

        public void Dispose() => _watcher?.Dispose();
    }
}
