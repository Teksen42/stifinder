using Stifinder.App.Navigation;

namespace Stifinder.App.Files;

internal sealed record DriveItem(string Name, string Path, long TotalBytes, long FreeBytes);

/// <summary>Where the folder view reads from: the disk, or the made-up files in --demo.</summary>
internal interface IFolderSource
{
    /// <summary>Everything in the folder, hidden files too. Throws <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/>.</summary>
    IReadOnlyList<FolderItem> Read(string folder, CancellationToken cancellationToken = default);

    PathKind Look(string path);

    IReadOnlyList<DriveItem> Drives();

    /// <summary>Calls back, on any thread, when something in the folder changes. Dispose to stop.</summary>
    IDisposable Watch(string folder, Action changed);
}
