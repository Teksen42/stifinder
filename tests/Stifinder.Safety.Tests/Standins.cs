#if STANDINS
// Empty versions of the index and the masking, which are being written elsewhere, so the tests compile before the merge.
// Switched off with <UseStandins>false</UseStandins> in the project file.
#pragma warning disable CS9113, CS0067, CA1822, CA1065

using Stifinder.Core.Model;
using Stifinder.Core.Settings;

namespace Stifinder.Core.Indexing;

public static class CprMasker
{
    public static string Mask(string text) => throw new NotImplementedException();
}

public sealed class FileIndexer(AppPaths paths, Func<AppSettings> settings) : IIndexControl
{
    public int Version => throw new NotImplementedException();

    public IndexProgress Progress => throw new NotImplementedException();

    public event EventHandler? Changed;

    public Task StartAsync(CancellationToken cancellationToken = default) => throw new NotImplementedException();

    public Task RescanAsync(CancellationToken cancellationToken = default) => throw new NotImplementedException();

    public Task RebuildAsync(CancellationToken cancellationToken = default) => throw new NotImplementedException();

    public Task WaitForIdleAsync(CancellationToken cancellationToken = default) => throw new NotImplementedException();

    public IReadOnlyList<FileEntry> Snapshot() => throw new NotImplementedException();

    public IReadOnlyDictionary<long, double> SearchContent(IReadOnlyCollection<string> normalizedTerms, int limit = 2000) => throw new NotImplementedException();

    public string? GetText(long fileId) => throw new NotImplementedException();

    public FileEntry? Find(string path) => throw new NotImplementedException();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
#endif
