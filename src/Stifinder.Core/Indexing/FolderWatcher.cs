namespace Stifinder.Core.Indexing;

/// <summary>Something happened to a path.</summary>
/// <param name="IsDeep">The path itself came or went, so everything below it may be different too.</param>
internal sealed record PathChange(string Path, bool IsDeep, string? OldPath = null);

/// <summary>Listens for changes in one folder and everything below it.</summary>
internal sealed class FolderWatcher : IDisposable
{
    private readonly FileSystemWatcher _watcher;

    /// <param name="lost">Windows had more changes than there was room for, or the folder itself is gone.</param>
    public FolderWatcher(string root, int bufferSize, Action<PathChange> changed, Action<FolderWatcher> lost)
    {
        Root = root;
        _watcher = new FileSystemWatcher(root)
        {
            IncludeSubdirectories = true,
            InternalBufferSize = bufferSize,

            // Attributes tell when OneDrive has fetched a file or let go of it.
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.Attributes,
        };
        _watcher.Created += (_, e) => changed(new PathChange(e.FullPath, IsDeep: true));
        _watcher.Deleted += (_, e) => changed(new PathChange(e.FullPath, IsDeep: true));
        _watcher.Changed += (_, e) => changed(new PathChange(e.FullPath, IsDeep: false));
        _watcher.Renamed += (_, e) => changed(new PathChange(e.FullPath, IsDeep: true, e.OldFullPath));
        _watcher.Error += (_, _) => lost(this);
        _watcher.EnableRaisingEvents = true;
    }

    public string Root { get; }

    public void Dispose() => _watcher.Dispose();
}
