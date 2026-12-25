using Stifinder.Core;
using Stifinder.Core.Model;
using Stifinder.Core.Settings;

namespace Stifinder.Cli.Tests;

/// <summary>Services for the commands without a disk, a database or Claude.</summary>
internal sealed class FakeServices(string root) : ICliServices
{
    public AppPaths Paths { get; } = new(root);

    public SettingsStore Settings => field ??= new SettingsStore(Paths);

    public FakeIndex Index { get; set; } = new();

    public FakeAssistant Assistant { get; } = new();

    public FakeTidy Tidy { get; } = new();

    public IReadOnlyList<ProjectInfo> Projects { get; set; } = [];

    /// <summary>Answers a question from the files in the index. The default finds nothing.</summary>
    public Func<string, IFileIndex, IReadOnlyList<SearchHit>> Answer { get; set; } = (_, _) => [];

    public string? Notice { get; set; }

    public string? Explanation { get; set; }

    public AppSettings? IndexSettings { get; private set; }

    public AppSettings? SearchSettings { get; private set; }

    public TimeProvider? SearchClock { get; private set; }

    public IAssistant? SearchAssistant { get; private set; }

    public IAssistant? TidyAssistant { get; private set; }

    public int AssistantsMade { get; private set; }

    public AssistantUsage? Usage { get; set; }

    public List<IFileIndex> Searched { get; } = [];

    public IIndexControl CreateIndex(Func<AppSettings> settings)
    {
        IndexSettings = settings();
        return Index;
    }

    public IAssistant CreateAssistant(Func<AppSettings> settings)
    {
        AssistantsMade++;
        return Assistant;
    }

    public ISmartSearch CreateSearch(IFileIndex index, IAssistant assistant, Func<AppSettings> settings, TimeProvider clock)
    {
        SearchSettings = settings();
        SearchClock = clock;
        SearchAssistant = assistant;
        Searched.Add(index);
        return new FakeSearch(this, index, assistant);
    }

    public ITidyService CreateTidy(IAssistant assistant, Func<AppSettings> settings)
    {
        TidyAssistant = assistant;
        return Tidy;
    }

    public IProjects CreateProjects(IFileIndex index) => new FakeProjects(Projects);

    public AssistantUsage? UsageOf(IAssistant assistant) => Usage;

    public static FileEntry File(long id, string path, ContentState state = ContentState.Indexed, FileKind? kind = null, DateTime? modified = null) => new(
        id,
        path,
        Path.GetFileName(path),
        Path.GetDirectoryName(path) ?? "",
        Path.GetExtension(path).TrimStart('.').ToLowerInvariant(),
        kind ?? FileKinds.FromExtension(Path.GetExtension(path)),
        1000,
        modified ?? new DateTime(2026, 12, 4, 9, 30, 0, DateTimeKind.Utc),
        new DateTime(2026, 12, 1, 9, 30, 0, DateTimeKind.Utc),
        state);

    public static SearchHit Hit(FileEntry entry, double score = 1, string reason = "Navnet passer", string? snippet = null) =>
        new(entry, score, [], snippet, [], reason);

    private sealed class FakeProjects(IReadOnlyList<ProjectInfo> all) : IProjects
    {
        public IReadOnlyList<ProjectInfo> Recent(int limit = 12) => [.. all.Take(limit)];
    }

    private sealed class FakeSearch(FakeServices services, IFileIndex index, IAssistant assistant) : ISmartSearch
    {
        public SearchResult SearchLocal(string question, int limit = 200, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var hits = services.Answer(question, index);
            return new(SearchQuery.Empty with { Raw = question }, [.. hits.Take(limit)], hits.Count, TimeSpan.FromMilliseconds(3));
        }

        public async Task<SmartAnswer> AskAsync(string question, CancellationToken cancellationToken = default)
        {
            var local = SearchLocal(question, cancellationToken: cancellationToken);
            if (!assistant.IsReady || services.Notice is not null)
            {
                return new(local, false, null, null, services.Notice);
            }

            var ranked = await assistant.RankAsync(question, [], cancellationToken);
            return new(local, true, services.Explanation ?? ranked.Explanation, local.Hits.Count > 0 ? local.Hits[0].Entry.Id : null, null);
        }
    }
}

internal sealed class FakeIndex : IIndexControl
{
    private readonly TaskCompletionSource _idle = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public List<FileEntry> Files { get; } = [];

    /// <summary>What the scan finds, on top of what was saved.</summary>
    public List<FileEntry> FoundByScan { get; } = [];

    /// <summary>False when the test ends the text reading itself, or never does.</summary>
    public bool FinishesByItself { get; set; } = true;

    public bool ScanEnds { get; set; } = true;

    public bool Started { get; private set; }

    public bool Disposed { get; private set; }

    public Exception? StartFails { get; set; }

    public IndexProgress Progress { get; set; } = new(0, 0, 0, false, null);

    public int Version => 1;

    public event EventHandler? Changed;

    public Task StartAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (StartFails is not null)
        {
            throw StartFails;
        }

        Started = true;
        Files.AddRange(FoundByScan);
        Progress = new(Files.Count, 1, 4, !FinishesByItself, ScanEnds ? DateTime.UtcNow : null);
        Changed?.Invoke(this, EventArgs.Empty);
        if (FinishesByItself)
        {
            _idle.TrySetResult();
        }

        return Task.CompletedTask;
    }

    public Task RescanAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task RebuildAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task WaitForIdleAsync(CancellationToken cancellationToken = default) => _idle.Task.WaitAsync(cancellationToken);

    public void Finish() => _idle.TrySetResult();

    public IReadOnlyList<FileEntry> Snapshot() => [.. Files];

    public IReadOnlyDictionary<long, double> SearchContent(IReadOnlyCollection<string> normalizedTerms, int limit = 2000) =>
        new Dictionary<long, double>();

    public string? GetText(long fileId) => "HEMMELIGT INDHOLD";

    public FileEntry? Find(string path) => Files.FirstOrDefault(file => file.Path == path);

    public ValueTask DisposeAsync()
    {
        Disposed = true;
        return ValueTask.CompletedTask;
    }
}

internal sealed class FakeAssistant : IAssistant
{
    public bool IsReady { get; set; } = true;

    public Task<Interpretation> InterpretAsync(string question, DateOnly today, CancellationToken cancellationToken = default) =>
        Task.FromResult(new Interpretation([], [], [], null, null, null, SortOrder.Relevance));

    public Task<RankedAnswer> RankAsync(string question, IReadOnlyList<RankCandidate> candidates, CancellationToken cancellationToken = default) =>
        Task.FromResult(new RankedAnswer([], null, "Claudes forklaring"));

    public Task<TidySuggestion> SuggestTidyAsync(string folderName, IReadOnlyList<TidyFile> files, IReadOnlyList<string> existingFolders, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task TestAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
}

internal sealed class FakeTidy : ITidyService
{
    public TidyPlan Plan { get; set; } = new("", [], false, null, null, null);

    public TidyOutcome Outcome { get; set; } = new("20261225-1200", 1, 0, []);

    public UndoOutcome Undone { get; set; } = new(1, []);

    public List<TidyHistoryItem> Items { get; } = [];

    public bool? AskedAi { get; private set; }

    public string? PlannedFolder { get; private set; }

    public IReadOnlyList<TidyItem>? Executed { get; private set; }

    public string? UndoneId { get; private set; }

    public Task<TidyPlan> PlanAsync(string folder, bool useAi, CancellationToken cancellationToken = default)
    {
        PlannedFolder = folder;
        AskedAi = useAi;
        return Task.FromResult(Plan with { Root = folder });
    }

    public Task<TidyOutcome> ExecuteAsync(string root, IReadOnlyList<TidyItem> items, IProgress<int>? progress = null, CancellationToken cancellationToken = default)
    {
        Executed = items;
        return Task.FromResult(Outcome);
    }

    public IReadOnlyList<TidyHistoryItem> History() => Items;

    public Task<UndoOutcome> UndoAsync(string journalId, CancellationToken cancellationToken = default)
    {
        UndoneId = journalId;
        return Task.FromResult(Undone);
    }
}
