using Stifinder.App.Files;
using Stifinder.App.Navigation;
using Stifinder.Core.Model;
using Stifinder.Core.Settings;
using static Stifinder.Core.Text.Speech;

namespace Stifinder.App.Demo;

internal sealed record DemoNode(string Path, bool IsFolder, long Size, DateTime ModifiedUtc, string? Text = null, bool IsHidden = false, bool IsCloudOnly = false)
{
    public string Name => System.IO.Path.GetFileName(Path) is { Length: > 0 } name ? name : Path;
}

/// <summary>A made-up disk that lives in memory. Everything can be moved, renamed and thrown away without touching a real file.</summary>
internal sealed class DemoWorld : IFolderSource, IDesktopFiles
{
    public const string User = @"C:\Users\demo";
    private readonly Lock _gate = new();
    private readonly Dictionary<string, DemoNode> _nodes = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<(string Folder, Action Changed)> _watchers = [];

    public DemoWorld()
    {
        DemoFiles.Fill(this);
    }

    public event EventHandler? Changed;

    public static IReadOnlyList<KnownFolder> KnownFolders =>
    [
        new(Say("Skrivebord", "Desktop"), User + @"\Desktop"),
        new(Say("Overførsler", "Downloads"), User + @"\Downloads"),
        new(Say("Dokumenter", "Documents"), User + @"\Documents"),
        new(Say("Billeder", "Pictures"), User + @"\Pictures"),
        new("GitHub", User + @"\Documents\GitHub"),
        new("OneDrive", User + @"\OneDrive"),
    ];

    /// <summary>Adds an item, and the folders above it.</summary>
    public DemoNode Add(DemoNode node)
    {
        lock (_gate)
        {
            for (var folder = Path.GetDirectoryName(node.Path); folder is not null && !_nodes.ContainsKey(folder); folder = Path.GetDirectoryName(folder))
            {
                _nodes[folder] = new DemoNode(folder, true, 0, node.ModifiedUtc);
            }

            return _nodes[node.Path] = node;
        }
    }

    public IReadOnlyList<DemoNode> All()
    {
        lock (_gate)
        {
            return [.. _nodes.Values];
        }
    }

    public DemoNode? Find(string path)
    {
        lock (_gate)
        {
            return _nodes.GetValueOrDefault(Path.TrimEndingDirectorySeparator(path));
        }
    }

    public IReadOnlyList<FolderItem> Read(string folder, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            return _nodes.ContainsKey(folder)
                ? [.. Children(folder).Select(node => new FolderItem(node.Path, node.Name, node.IsFolder, node.Size, node.ModifiedUtc, node.IsHidden, node.IsCloudOnly))]
                : throw new DirectoryNotFoundException();
        }
    }

    public PathKind Look(string path) => Find(path) switch
    {
        null => PathKind.Missing,
        { IsFolder: true } => PathKind.Folder,
        _ => PathKind.File,
    };

    public IReadOnlyList<DriveItem> Drives() => [new("Windows (C:)", @"C:\", 163_000_000_000)];

    public IDisposable Watch(string folder, Action changed)
    {
        var watcher = (folder, changed);
        lock (_gate)
        {
            _watchers.Add(watcher);
        }

        return new Subscription(() =>
        {
            lock (_gate)
            {
                _watchers.Remove(watcher);
            }
        });
    }

    public void Move(string source, string destination)
    {
        lock (_gate)
        {
            if (_nodes.ContainsKey(destination))
            {
                throw new IOException(Say($"Der findes allerede noget med navnet “{Path.GetFileName(destination)}”.", $"There is already something with the name “{Path.GetFileName(destination)}”."));
            }

            MoveTree(source, destination, remove: true);
        }

        Announce(Path.GetDirectoryName(source), Path.GetDirectoryName(destination));
    }

    public void Recycle(string path)
    {
        lock (_gate)
        {
            foreach (var key in _nodes.Keys.Where(key => IsAtOrBelow(key, path)).ToList())
            {
                _nodes.Remove(key);
            }
        }

        Announce(Path.GetDirectoryName(path));
    }

    public void CopyInto(IReadOnlyList<string> paths, string targetFolder, IntPtr owner) => PutInto(paths, targetFolder, remove: false);

    public void MoveInto(IReadOnlyList<string> paths, string targetFolder, IntPtr owner) => PutInto(paths, targetFolder, remove: true);

    public void RecycleAll(IReadOnlyList<string> paths, IntPtr owner)
    {
        foreach (var path in paths)
        {
            Recycle(path);
        }
    }

    public string Rename(string path, string newName)
    {
        if (newName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            throw new IOException(Say("Et navn må ikke indeholde \\ / : * ? \" < > |", "A name cannot contain \\ / : * ? \" < > |"));
        }

        var renamed = Path.Combine(Path.GetDirectoryName(path)!, newName);
        Move(path, renamed);
        return renamed;
    }

    public string CreateFolder(string parent, string? name = null)
    {
        string path;
        lock (_gate)
        {
            path = Free(Path.Combine(parent, name ?? Say("Ny mappe", "New folder")));
            _nodes[path] = new DemoNode(path, true, 0, DateTime.UtcNow);
        }

        Announce(parent);
        return path;
    }

    private void PutInto(IReadOnlyList<string> paths, string targetFolder, bool remove)
    {
        lock (_gate)
        {
            foreach (var path in paths)
            {
                MoveTree(path, Free(Path.Combine(targetFolder, Path.GetFileName(path))), remove);
            }
        }

        Announce([.. paths.Select(Path.GetDirectoryName), targetFolder]);
    }

    private void MoveTree(string source, string destination, bool remove)
    {
        foreach (var node in _nodes.Values.Where(node => IsAtOrBelow(node.Path, source)).ToList())
        {
            if (remove)
            {
                _nodes.Remove(node.Path);
            }

            Add(node with { Path = destination + node.Path[source.Length..] });
        }
    }

    private IEnumerable<DemoNode> Children(string folder) =>
        _nodes.Values.Where(node => string.Equals(Path.GetDirectoryName(node.Path), folder, StringComparison.OrdinalIgnoreCase));

    private string Free(string path)
    {
        var candidate = path;
        for (var number = 2; _nodes.ContainsKey(candidate); number++)
        {
            candidate = Path.Combine(Path.GetDirectoryName(path)!, $"{Path.GetFileNameWithoutExtension(path)} ({number}){Path.GetExtension(path)}");
        }

        return candidate;
    }

    private void Announce(params string?[] folders)
    {
        List<Action> callbacks;
        lock (_gate)
        {
            callbacks = [.. _watchers.Where(watcher => folders.Contains(watcher.Folder, StringComparer.OrdinalIgnoreCase)).Select(watcher => watcher.Changed)];
        }

        callbacks.ForEach(callback => callback());
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private static bool IsAtOrBelow(string path, string root) =>
        string.Equals(path, root, StringComparison.OrdinalIgnoreCase) || path.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase);

    private sealed class Subscription(Action end) : IDisposable
    {
        private Action? _end = end;

        public void Dispose() => Interlocked.Exchange(ref _end, null)?.Invoke();
    }
}
