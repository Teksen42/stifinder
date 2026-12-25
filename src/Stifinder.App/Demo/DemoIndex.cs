using Stifinder.Core.Model;

namespace Stifinder.App.Demo;

/// <summary>An index over the made-up files. It counts for a while first, so the quiet line on the front page can be seen.</summary>
internal sealed class DemoIndex : IIndexControl
{
    private const int Total = 3800;
    private readonly DemoWorld _world;
    private readonly CancellationTokenSource _stop = new();
    private IReadOnlyList<FileEntry> _entries = [];
    private volatile IndexProgress _progress = new(0, 0, 0, false, null);
    private int _version;

    public DemoIndex(DemoWorld world)
    {
        _world = world;
        _world.Changed += (_, _) => Read();
        Read();
    }

    public event EventHandler? Changed;

    public int Version => _version;

    public IndexProgress Progress => _progress;

    public IReadOnlyList<FileEntry> Snapshot() => _entries;

    public IReadOnlyDictionary<long, double> SearchContent(IReadOnlyCollection<string> normalizedTerms, int limit = 2000) => new Dictionary<long, double>();

    public string? GetText(long fileId) => _entries.FirstOrDefault(entry => entry.Id == fileId) is { } found ? _world.Find(found.Path)?.Text : null;

    public FileEntry? Find(string path) => _entries.FirstOrDefault(entry => string.Equals(entry.Path, path, StringComparison.OrdinalIgnoreCase));

    public Task StartAsync(CancellationToken cancellationToken = default)
    {
        _ = CountAsync(1240, 170);
        return Task.CompletedTask;
    }

    /// <summary>How many times the folders have been gone through again, for the tests.</summary>
    public int Rescans { get; private set; }

    public Task RescanAsync(CancellationToken cancellationToken = default)
    {
        Rescans++;
        return CountAsync(3300, 125);
    }

    public Task RebuildAsync(CancellationToken cancellationToken = default) => CountAsync(0, 95);

    public Task WaitForIdleAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <summary>Holds the counting at a number, so a picture is the same every time.</summary>
    public void Freeze(int done)
    {
        _stop.Cancel();
        Set(done, isRunning: done < Total);
    }

    public ValueTask DisposeAsync()
    {
        _stop.Cancel();
        _stop.Dispose();
        return ValueTask.CompletedTask;
    }

    private async Task CountAsync(int from, int step)
    {
        for (var done = from; done < Total && !_stop.IsCancellationRequested; done += step)
        {
            Set(done, isRunning: true);
            await Task.Delay(600).ConfigureAwait(false);
        }

        if (!_stop.IsCancellationRequested)
        {
            Set(Total, isRunning: false);
        }
    }

    private void Set(int done, bool isRunning)
    {
        _progress = new(Total + 612, done, Total, isRunning, isRunning ? _progress.LastFullScanUtc : DateTime.UtcNow);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void Read()
    {
        _entries =
        [
            .. _world.All().Where(node => node.Path.StartsWith(DemoWorld.User + "\\", StringComparison.Ordinal) && !node.IsHidden).Select(node => new FileEntry(
                StableId(node.Path),
                node.Path,
                node.Name,
                Path.GetDirectoryName(node.Path)!,
                node.IsFolder ? "" : Path.GetExtension(node.Name).TrimStart('.').ToLowerInvariant(),
                node.IsFolder ? FileKind.Folder : FileKinds.FromExtension(Path.GetExtension(node.Name)),
                node.Size,
                node.ModifiedUtc,
                node.ModifiedUtc,
                node.IsCloudOnly ? ContentState.CloudOnly : node.Text is null ? ContentState.NotApplicable : ContentState.Indexed)),
        ];
        Interlocked.Increment(ref _version);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private static long StableId(string path)
    {
        var id = 17L;
        foreach (var letter in path)
        {
            id = unchecked((id * 31) + letter);
        }

        return id & 0x7FFF_FFFF_FFFF;
    }
}
