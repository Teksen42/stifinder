#if STANDINS
// Empty versions of the parts that are being written elsewhere, so the tests compile before the merge.
// Switched off with <UseStandins>false</UseStandins> in the project file.
#pragma warning disable CS9113, CS0067, CA1822, CA1065

using Stifinder.Core.Model;
using Stifinder.Core.Settings;

namespace Stifinder.Core.Indexing
{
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
}

namespace Stifinder.Core.Tidy
{
    public sealed class TidyService(AppPaths paths, IFileOperations files, IAssistant assistant, Func<AppSettings> settings, TimeProvider? time = null) : ITidyService
    {
        public Task<TidyPlan> PlanAsync(string folder, bool useAi, CancellationToken cancellationToken = default) => throw new NotImplementedException();

        public Task<TidyOutcome> ExecuteAsync(string root, IReadOnlyList<TidyItem> items, IProgress<int>? progress = null, CancellationToken cancellationToken = default) => throw new NotImplementedException();

        public IReadOnlyList<TidyHistoryItem> History() => throw new NotImplementedException();

        public Task<UndoOutcome> UndoAsync(string journalId, CancellationToken cancellationToken = default) => throw new NotImplementedException();
    }
}

namespace Stifinder.Core.Ai
{
    public sealed class KeyStore(AppPaths paths) : IKeyStore
    {
        public bool HasKey => throw new NotImplementedException();

        public string? Hint => throw new NotImplementedException();

        public void Save(string key) => throw new NotImplementedException();

        public void Remove() => throw new NotImplementedException();

        public string? Read() => throw new NotImplementedException();
    }
}

namespace Stifinder.Core.Search
{
    public sealed class QueryParser
    {
        public SearchQuery Parse(string question, DateTime nowLocal) => throw new NotImplementedException();
    }

    public sealed class SearchEngine(IFileIndex index);

    public sealed class SmartSearch(SearchEngine engine, QueryParser parser, IFileIndex index, IAssistant assistant, Func<AppSettings> settings, TimeProvider? time = null) : ISmartSearch
    {
        public SearchResult SearchLocal(string question, int limit = 200, CancellationToken cancellationToken = default) => throw new NotImplementedException();

        public Task<SmartAnswer> AskAsync(string question, CancellationToken cancellationToken = default) => throw new NotImplementedException();
    }
}
#endif
