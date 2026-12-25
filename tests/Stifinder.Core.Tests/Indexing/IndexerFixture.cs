using System.Diagnostics;
using Stifinder.Core.Indexing;
using Stifinder.Core.Model;
using Stifinder.Core.Settings;

namespace Stifinder.Core.Tests.Indexing;

/// <summary>An indexer on folders of its own, with short waits.</summary>
internal sealed class IndexerFixture : IAsyncDisposable
{
    private readonly TempFolder _data = new();

    public IndexerFixture(IndexerOptions? options = null)
    {
        Files = new TempFolder();
        Paths = new AppPaths(_data.Path);
        Settings = new AppSettings { IndexedFolders = [Files.Path], ReadTextInImages = false };
        Options = options ?? Fast;
        Index = Create();
    }

    public static IndexerOptions Fast { get; } = new()
    {
        WatchDelay = TimeSpan.FromMilliseconds(60),
        LongestWatchDelay = TimeSpan.FromMilliseconds(500),
        PublishInterval = TimeSpan.FromMilliseconds(30),
        BatteryCheckInterval = TimeSpan.FromMilliseconds(30),
        IsBatteryLow = () => false,
    };

    public static CancellationToken Token => TestContext.Current.CancellationToken;

    public TempFolder Files { get; }

    public AppPaths Paths { get; }

    public AppSettings Settings { get; set; }

    public IndexerOptions Options { get; set; }

    public FileIndexer Index { get; private set; }

    public FileIndexer Create() => new(Paths, () => Settings, Options);

    public async Task StartAsync()
    {
        await Index.StartAsync(Token);
        await IdleAsync();
    }

    public Task IdleAsync() => Index.WaitForIdleAsync(Token).WaitAsync(TimeSpan.FromSeconds(30), Token);

    /// <summary>Closes and opens again, as when the computer has been restarted.</summary>
    public async Task RestartAsync()
    {
        await Index.DisposeAsync();
        Index = Create();
        await StartAsync();
    }

    /// <summary>Waits until some files have been read, but not for all of them.</summary>
    public async Task UntilStartedAsync()
    {
        while (Index.Progress.ContentDone == 0)
        {
            await Task.Delay(1, Token);
        }
    }

    public void Replace(FileIndexer index) => Index = index;

    /// <summary>For what Windows tells about in its own time.</summary>
    public async Task UntilAsync(Func<bool> condition, string what)
    {
        var clock = Stopwatch.StartNew();
        while (!condition())
        {
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(20), "Skete ikke: " + what);
            await Task.Delay(15, Token);
        }

        await IdleAsync();
    }

    public FileEntry Entry(string relativePath) =>
        Index.Find(Files.Combine(relativePath)) ?? throw new Xunit.Sdk.XunitException("Ikke i indekset: " + relativePath);

    public bool Has(string relativePath) => Index.Find(Files.Combine(relativePath)) is not null;

    public string? Text(string relativePath) => Index.GetText(Entry(relativePath).Id);

    public string[] Names() => [.. Index.Snapshot().Select(entry => Path.GetRelativePath(Files.Path, entry.Path)).Order(StringComparer.Ordinal)];

    /// <summary>The names of the files with any of the words in their text.</summary>
    public string[] Search(params string[] terms)
    {
        var hits = Index.SearchContent(terms);
        return [.. Index.Snapshot().Where(entry => hits.ContainsKey(entry.Id)).Select(entry => entry.Name).Order(StringComparer.Ordinal)];
    }

    public async ValueTask DisposeAsync()
    {
        await Index.DisposeAsync();
        Files.Dispose();
        _data.Dispose();
    }
}
