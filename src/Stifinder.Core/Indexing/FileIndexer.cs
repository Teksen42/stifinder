using System.Diagnostics;
using Microsoft.Data.Sqlite;
using Stifinder.Core.Model;
using Stifinder.Core.Settings;

namespace Stifinder.Core.Indexing;

/// <summary>
/// Keeps an index of the user's files and the text in them.
/// <para>
/// One thread looks at the disk, a few quiet ones read files, and one writes to the database. The files are only ever
/// read, never changed, and a file that OneDrive has in the cloud is not opened at all.
/// </para>
/// </summary>
public sealed class FileIndexer : IIndexControl
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(2);

    private readonly AppPaths _paths;
    private readonly Func<AppSettings> _settings;
    private readonly IndexerOptions _options;
    private readonly IndexLog _log;
    private readonly Catalog _catalog = new();
    private readonly WorkTracker _tracker;
    private readonly ReadingQueue _queue;
    private readonly DiskWatch _disk;
    private readonly CancellationTokenSource _stop = new();
    private readonly Lock _startGate = new();
    private readonly Lock _publishGate = new();
    private readonly Timer _publishTimer;
    private readonly ReadingHost? _readingHost;

    private Task? _start;
    private Task? _dispose;
    private FileStream? _ownership;
    private CrashGuard? _guard;
    private DatabaseWriter? _writer;
    private IndexDatabase? _readOnly;
    private ReadingPool<ReadingAnswer>? _textPool;
    private ReadingPool<ReadingAnswer>? _slowPool;
    private volatile bool _readPictures;
    private volatile FileEntry[] _snapshot = [];
    private int _version;
    private long _lastScanTicks;
    private bool _isStale;
    private bool _isPublishPlanned;
    private long _lastPublish;
    private int _raising;
    private int _sinceTidying;
    private long _lastScrub;
    private int _isScrubbing;

    public FileIndexer(AppPaths paths, Func<AppSettings> settings)
        : this(paths, settings, new IndexerOptions())
    {
    }

    /// <param name="readerProgram">
    /// The program file to start as a reading process, so the files are read outside the program itself. See
    /// <see cref="ReadingWorker"/>. Null reads them in the program.
    /// </param>
    public FileIndexer(AppPaths paths, Func<AppSettings> settings, string? readerProgram)
        : this(paths, settings, new IndexerOptions(), readerProgram is null ? null : new ReadingHost(readerProgram))
    {
    }

    internal FileIndexer(AppPaths paths, Func<AppSettings> settings, IndexerOptions options, ReadingHost? readingHost)
        : this(paths, settings, readingHost is null ? options : options with { ReadText = readingHost.ReadText, ReadPicture = readingHost.ReadPicture })
    {
        _readingHost = readingHost;
        if (readingHost is not null)
        {
            readingHost.Log = (what, error) => _log.Write(what, error);
        }
    }

    internal FileIndexer(AppPaths paths, Func<AppSettings> settings, IndexerOptions options)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(settings);
        _paths = paths;
        _settings = settings;
        _options = options;
        _log = new IndexLog(paths.LogFile);
        _tracker = new WorkTracker(BeforeIdle, OnWorkChanged);
        _queue = new ReadingQueue(_tracker, options.IsBatteryLow, options.BatteryCheckInterval);
        _disk = new DiskWatch(options, _tracker, _log, ReadScope, ScanAll, ScanSome);
        _publishTimer = new Timer(_ => PublishNow());
    }

    /// <summary>
    /// Something about the index has changed. Raised at most a few times a second and never on the thread that did the
    /// work, so a slow listener holds nothing up.
    /// </summary>
    public event EventHandler? Changed;

    public int Version => Volatile.Read(ref _version);

    public IndexProgress Progress
    {
        get
        {
            var (files, done, total) = _catalog.Count();
            var lastScan = Interlocked.Read(ref _lastScanTicks);
            return new IndexProgress(files, done, total, !_tracker.IsIdle, lastScan == 0 ? null : new DateTime(lastScan, DateTimeKind.Utc));
        }
    }

    private IndexDatabase? Database => _writer?.Database ?? _readOnly;

    public IReadOnlyList<FileEntry> Snapshot() => _snapshot;

    public FileEntry? Find(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return PathText.Clean(path) is { } clean ? _catalog.Find(clean) : null;
    }

    public IReadOnlyDictionary<long, double> SearchContent(IReadOnlyCollection<string> normalizedTerms, int limit = 2000)
    {
        ArgumentNullException.ThrowIfNull(normalizedTerms);
        return Read(database => database.Search(normalizedTerms, limit)) ?? new Dictionary<long, double>();
    }

    public IReadOnlyCollection<string> SimilarWords(string normalizedWord, int mistakes)
    {
        ArgumentNullException.ThrowIfNull(normalizedWord);
        return Read(database => database.SimilarWords(normalizedWord, mistakes, _options.LookForWords)) ?? [];
    }

    public bool HasWord(string normalizedWord)
    {
        ArgumentNullException.ThrowIfNull(normalizedWord);
        return Read(database => database.HasWord(normalizedWord) ? normalizedWord : null) is not null;
    }

    public string? GetText(long fileId) => Read(database => database.GetText(fileId));

    public Task StartAsync(CancellationToken cancellationToken = default)
    {
        lock (_startGate)
        {
            ObjectDisposedException.ThrowIf(_dispose is not null, this);
            _start ??= Task.Run(Start, CancellationToken.None);
            return _start.WaitAsync(cancellationToken);
        }
    }

    public async Task RescanAsync(CancellationToken cancellationToken = default)
    {
        await StartAsync(cancellationToken).ConfigureAwait(false);
        if (_readOnly is not null)
        {
            await Task.Run(LoadSaved, cancellationToken).ConfigureAwait(false);
            return;
        }

        await _disk.RequestFullScan(startOver: false).WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task RebuildAsync(CancellationToken cancellationToken = default)
    {
        await StartAsync(cancellationToken).ConfigureAwait(false);
        if (_readOnly is null)
        {
            await _disk.RequestFullScan(startOver: true).WaitAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task WaitForIdleAsync(CancellationToken cancellationToken = default)
    {
        Task? start;
        lock (_startGate)
        {
            start = _start;
        }

        if (start is not null)
        {
            await start.WaitAsync(cancellationToken).ConfigureAwait(false);
        }

        await _tracker.WaitAsync().WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    public ValueTask DisposeAsync()
    {
        lock (_startGate)
        {
            _dispose ??= Task.Run(CloseAsync);
            return new ValueTask(_dispose);
        }
    }

    private void Start()
    {
        _ownership = TakeOwnership();
        if (_ownership is null)
        {
            // The window is open and the command line tool is used at the same time. Two writers would ruin each other's work.
            _log.Write("En anden Stifinder passer allerede indekset. Det gemte indeks bruges, som det er.");
            LoadSaved();
            return;
        }

        _guard = CrashGuard.Open(_paths.IndexDatabase + ".igang");
        var database = IndexDatabase.Open(_paths.IndexDatabase);
        List<StoredFile> files;
        try
        {
            files = database.Load();
        }
        catch (SqliteException e) when (IndexDatabase.IsDamage(e))
        {
            _log.Write("Databasen er ødelagt og bygges op igen.");
            database.Dispose();
            IndexDatabase.Delete(_paths.IndexDatabase);
            database = IndexDatabase.Open(_paths.IndexDatabase);
            files = [];
        }

        var suspects = _catalog.Load(files, _guard.Suspects);
        if (suspects.Count > 0)
        {
            _log.Write($"Programmet stoppede sidst, mens {suspects.Count} filer blev læst. Sker det to gange for en fil, bliver den ikke læst igen.");
            foreach (var suspect in suspects)
            {
                _log.Write($"Blev læst, da programmet stoppede (gang nr. {suspect.Crashes}).", file: suspect.Path);
            }

            database.Write(() => suspects.ForEach(database.SaveFile));
        }

        Interlocked.Exchange(ref _lastScanTicks, database.LastFullScanUtc?.Ticks ?? 0);
        MarkStale();
        PublishNow();

        _writer = new DatabaseWriter(_paths.IndexDatabase, database, _log, () => _queue.HasText, () => _ = _disk.RequestFullScan(startOver: true));
        _writer.Start();
        _textPool = new ReadingPool<ReadingAnswer>("Stifinder: læser", ThreadPriority.BelowNormal, _options.TextTimeout, _queue.TakeText, ReadText, Finish);
        _textPool.Start(_options.TextThreads);
        _slowPool = new ReadingPool<ReadingAnswer>("Stifinder: billeder", ThreadPriority.Lowest, _options.PictureTimeout, _queue.TakeSlow, ReadSlow, FinishSlow);
        _slowPool.Start(_options.PictureThreads);
        _ = _disk.RequestFullScan(startOver: false);
        _disk.Start(_stop.Token);
    }

    /// <summary>Only one indexer at a time may write to the index. Null when there is another one.</summary>
    private FileStream? TakeOwnership()
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return new FileStream(_paths.IndexDatabase + ".laas", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
            }
            catch (IOException e) when (e.HResult == SharingViolation)
            {
                return null;
            }
            catch (UnauthorizedAccessException) when (attempt < 5)
            {
                Thread.Sleep(100); // it is also what Windows says while another one is closing the file
            }
        }
    }

    /// <summary>For the one that may only read.</summary>
    private void LoadSaved()
    {
        try
        {
            _readOnly ??= IndexDatabase.Open(_paths.IndexDatabase);
            _catalog.Load(_readOnly.Load(), new HashSet<long>());
            Interlocked.Exchange(ref _lastScanTicks, _readOnly.LastFullScanUtc?.Ticks ?? 0);
        }
        catch (Exception e) when (e is SqliteException or IOException or UnauthorizedAccessException)
        {
            _log.Write("Det gemte indeks kunne ikke læses.", e);
        }

        MarkStale();
        PublishNow();
    }

    private async Task CloseAsync()
    {
        Task? start;
        lock (_startGate)
        {
            start = _start;
        }

        if (start is not null)
        {
            await start.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }

        await _stop.CancelAsync().ConfigureAwait(false);
        _queue.Close();
        _disk.Stop(Patience);
        _readingHost?.Dispose(); // stops the reading processes, so the threads that wait for them come back at once
        _textPool?.Stop(Patience);
        _slowPool?.Stop(Patience);
        _writer?.Stop(Patience * 5);
        _tracker.Stop();
        await _publishTimer.DisposeAsync().ConfigureAwait(false);
        _readOnly?.Dispose();
        _guard?.Dispose();
        _ownership?.Dispose();
        _writer?.Dispose();
        _textPool?.Dispose();
        _slowPool?.Dispose();
        _disk.Dispose();
        _stop.Dispose();
    }

    // Looking at the disk. Runs on the thread of DiskWatch.

    private void ScanAll(ScanScope scope, bool startOver)
    {
        if (startOver)
        {
            _writer!.StartOver();
            _catalog.ForgetContent(Save);
            MarkStale();
        }

        // The very first time the files are shown as they are found. Later they are all compared at once, so moved files can be recognized.
        var isFirst = _catalog.IsEmpty;
        var result = FolderScanner.Scan(scope.Roots, scope.Rules, _stop.Token, isFirst ? found => Apply(found, _ => false, []) : null);
        var unreadable = result.Unreadable.ToHashSet(StringComparer.OrdinalIgnoreCase);
        Apply(result.Items, path => unreadable.Count == 0 || !PathText.IsBelowAny(path, unreadable), []);
        foreach (var folder in unreadable)
        {
            _log.Write("Mappen kunne ikke læses.", file: folder);
        }

        PublishNow(); // whoever asked for the scan can see the result when it is over
        var now = DateTime.UtcNow;
        Interlocked.Exchange(ref _lastScanTicks, now.Ticks);
        _tracker.Begin();
        _writer!.Add(new DatabaseChange(database => database.LastFullScanUtc = now, _ => _tracker.End()));
    }

    private void ScanSome(ScanScope scope, IReadOnlyList<PathChange> pathChanges)
    {
        var found = new List<ScannedItem>();
        var missing = new HashSet<string>(StringComparer.OrdinalIgnoreCase); // with everything below
        var scanned = new HashSet<string>(StringComparer.OrdinalIgnoreCase); // with everything below
        var unreadable = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var probes = new Dictionary<string, PathProbe>(StringComparer.OrdinalIgnoreCase);
        foreach (var change in pathChanges.OrderBy(change => change.Path.Length))
        {
            var path = change.Path;
            if (PathText.IsAtOrBelowAny(path, scanned) || PathText.IsAtOrBelowAny(path, missing) || scope.RootOf(path) is not { } root)
            {
                continue;
            }

            if (!probes.TryGetValue(root, out var probe))
            {
                probes[root] = probe = new PathProbe(root, scope.Rules);
            }

            var item = probe.IsIncluded(path, out var inProject) ? FolderScanner.Look(path, inProject) : null;
            if (item is null)
            {
                missing.Add(path);
            }
            else if (item.IsFolder && (change.IsDeep || _catalog.Find(path) is not { IsFolder: true }))
            {
                var below = FolderScanner.ScanBelow(item, scope.Rules, _stop.Token);
                found.AddRange(below.Items);
                unreadable.UnionWith(below.Unreadable);
                scanned.Add(path);
            }
            else
            {
                found.Add(item);
            }
        }

        var renames = pathChanges.Where(change => change.OldPath is not null).Select(change => (change.OldPath!, change.Path)).ToList();
        Apply(found, ShouldBeFound, renames);

        bool ShouldBeFound(string path) =>
            (PathText.IsAtOrBelowAny(path, missing) || PathText.IsAtOrBelowAny(path, scanned)) &&
            (unreadable.Count == 0 || !PathText.IsBelowAny(path, unreadable));
    }

    private void Apply(IReadOnlyList<ScannedItem> found, Func<string, bool> shouldBeFound, IReadOnlyList<(string Old, string New)> renames)
    {
        var changes = _catalog.Reconcile(found, shouldBeFound, renames, _readPictures, Save);
        if (changes.IsEmpty)
        {
            Enqueue(changes.Jobs); // nothing to save first: the rows are as they were
        }
        else
        {
            MarkStale();
        }
    }

    /// <summary>
    /// Hands the changes to the writer. Called inside the lock of the catalog, so it must not wait.
    /// <para>
    /// The files are only read when their rows have been saved. A file that takes the whole program down is found again
    /// through its row (see <see cref="CrashGuard"/>), so a file read before its row was saved could do it at every start.
    /// </para>
    /// </summary>
    private void Save(CatalogChanges changes)
    {
        if (changes.IsEmpty)
        {
            return;
        }

        _tracker.Begin();
        Interlocked.Add(ref _sinceTidying, changes.Removed.Count);
        _writer!.Add(new DatabaseChange(
            database =>
            {
                changes.Removed.ForEach(database.Remove);
                changes.Saved.ForEach(database.SaveFile);
                changes.Emptied.ForEach(id => database.SaveText(id, null));
            },
            _ =>
            {
                Enqueue(changes.Jobs);
                _tracker.End();
            }));
    }

    /// <summary>What to look at, from the settings as they are now.</summary>
    private ScanScope ReadScope()
    {
        var settings = _settings();
        _readPictures = settings.ReadTextInImages && _options.CanReadPictures();
        var rules = new ScanRules([.. settings.ExcludedFolders, _paths.Root]);
        return new ScanScope(rules.Roots(settings.IndexedFolders), rules);
    }

    // Reading files. Runs on the threads of the two pools.

    private void Enqueue(List<ReadingJob> jobs)
    {
        foreach (var job in jobs)
        {
            if (job.IsSlow)
            {
                _tracker.PictureWaits();
            }
            else
            {
                _tracker.Begin();
            }
        }

        if (jobs.Count > 0)
        {
            _queue.Add(jobs);
        }
    }

    private ReadingAnswer ReadSlow(ReadingJob job, CancellationToken cancellationToken) =>
        job.IsPicture ? ReadPicture(job, cancellationToken) : ReadText(job, cancellationToken);

    private ReadingAnswer ReadText(ReadingJob job, CancellationToken cancellationToken) => ReadSafely(job, () =>
    {
        try
        {
            var result = _options.ReadText(job.Path, job.Reader, _options.Limits, cancellationToken);
            var text = StoredText.From(result.Masked);
            return !result.LooksScanned ? new ReadingAnswer(ContentState.Indexed, Recognition.None, text)
                : _readPictures ? new ReadingAnswer(ContentState.Pending, Recognition.Wanted, text)
                : new ReadingAnswer(ContentState.Indexed, Recognition.Wanted, text);
        }
        catch (Exception e) when (job.Reader == FileReader.Pdf && _readPictures && IsBroken(e))
        {
            // Windows can often show a PDF that the text reader cannot make sense of, and then the pages can be recognized.
            return new ReadingAnswer(ContentState.Pending, Recognition.Wanted, null);
        }
    });

    private ReadingAnswer ReadPicture(ReadingJob job, CancellationToken cancellationToken) => ReadSafely(job, () =>
    {
        var before = GetText(job.FileId);
        try
        {
            var recognized = _options.ReadPicture(job.Path, job.Reader, _options.Limits, cancellationToken);
            var text = before is null ? recognized : MaskedText.From(before + "\n" + recognized.Value, _options.Limits.MaxCharacters);
            return new ReadingAnswer(ContentState.Indexed, Recognition.Done, StoredText.From(text));
        }
        catch (Exception e) when (before is not null && IsBroken(e))
        {
            return new ReadingAnswer(ContentState.Indexed, Recognition.Done, StoredText.From(MaskedText.From(before)));
        }
    });

    private ReadingAnswer ReadSafely(ReadingJob job, Func<ReadingAnswer> read)
    {
        if (_stop.IsCancellationRequested || !_catalog.IsWanted(job))
        {
            return new ReadingAnswer(ContentState.Failed, Recognition.None, null); // nobody is waiting for the answer
        }

        var place = _guard!.Enter(job.FileId);
        try
        {
            return read();
        }
        catch (CloudOnlyException)
        {
            return new ReadingAnswer(ContentState.CloudOnly, Recognition.None, null);
        }
        catch (Exception e) when (IsPassing(e))
        {
            return new ReadingAnswer(ContentState.Failed, Recognition.None, null, RetryWhenSeen: true);
        }
        catch (Exception e) when (job.Reader == FileReader.Picture && e.HResult == NoCodec)
        {
            return new ReadingAnswer(ContentState.NotApplicable, Recognition.Done, null);
        }
        catch (OperationCanceledException)
        {
            return new ReadingAnswer(ContentState.Failed, Recognition.None, null); // too late, and written down when it was given up on
        }
#pragma warning disable CA1031 // Anything can come out of a broken file, and none of it may stop the rest.
        catch (Exception e)
#pragma warning restore CA1031
        {
            _log.Write($"Kunne ikke læse {job.Reader}.", e.InnerException ?? e, job.Path);
            return new ReadingAnswer(ContentState.Failed, Recognition.None, null);
        }
        finally
        {
            _guard.Leave(place);
        }
    }

    private const int NoCodec = unchecked((int)0x88982F50); // WINCODEC_ERR_COMPONENTNOTFOUND, for example HEIC without the add-on from the Store
    private const int SharingViolation = unchecked((int)0x8007_0020);

    /// <summary>The file itself is the problem, so trying again will not help.</summary>
    private static bool IsBroken(Exception e) =>
        e is not (OperationCanceledException or CloudOnlyException or UglyToad.PdfPig.Exceptions.PdfDocumentEncryptedException or ReadingFailedException { IsEncrypted: true }) &&
        !IsPassing(e);

    /// <summary>Locked by another program, or gone. Says nothing about the file, so it is tried again when it is seen next.</summary>
    private static bool IsPassing(Exception e) => ReadingWorker.IsPassing(e);

    private void FinishSlow(ReadingJob job, ReadingAnswer? answer)
    {
        _queue.SlowDone(job);
        Finish(job, answer);
    }

    /// <summary>Saves an answer. The job counts as work until that has happened.</summary>
    private void Finish(ReadingJob job, ReadingAnswer? answer)
    {
        if (answer is null)
        {
            _log.Write($"Gav op efter for lang tid ({job.Reader}).", file: job.Path);
            answer = job.Reader == FileReader.Pdf && !job.IsPicture && _readPictures
                ? new ReadingAnswer(ContentState.Pending, Recognition.Wanted, null)
                : new ReadingAnswer(ContentState.Failed, Recognition.None, null);
        }

        Interlocked.Increment(ref _sinceTidying);
        if (_stop.IsCancellationRequested)
        {
            _tracker.End(); // half an answer is no answer
            return;
        }

        _writer!.Add(new DatabaseChange(
            database =>
            {
                if (_catalog.Preview(job, answer) is { } row)
                {
                    database.SaveFile(row);
                    database.SaveText(row.Id, answer.Text);
                }
            },
            saved =>
            {
                var next = _catalog.Accept(job, saved ? answer : new ReadingAnswer(ContentState.Failed, Recognition.None, null, RetryWhenSeen: true));
                if (next is not null)
                {
                    Enqueue([next]);
                }

                MarkStale();
                _tracker.End();
            }));
    }

    private T? Read<T>(Func<IndexDatabase, T?> read)
        where T : class
    {
        if (Database is not { } database)
        {
            return null;
        }

        try
        {
            return read(database);
        }
        catch (SqliteException e)
        {
            if (IndexDatabase.IsDamage(e) && _writer is not null)
            {
                _writer.ReportDamage();
            }
            else
            {
                _log.Write("Søgning i databasen gik galt.", e);
            }

            return null;
        }
        catch (InvalidDataException e)
        {
            _log.Write("En gemt tekst kunne ikke pakkes ud.", e);
            return null;
        }
    }

    // Showing the changes to the rest of the program.

    private void MarkStale()
    {
        lock (_publishGate)
        {
            _isStale = true;
            if (_isPublishPlanned || _stop.IsCancellationRequested)
            {
                return;
            }

            _isPublishPlanned = true;
            var wait = _options.PublishInterval - Stopwatch.GetElapsedTime(_lastPublish);
            _publishTimer.Change(_lastPublish == 0 || wait < TimeSpan.Zero ? TimeSpan.Zero : wait, Timeout.InfiniteTimeSpan);
        }
    }

    private void PublishNow()
    {
        lock (_publishGate)
        {
            _isPublishPlanned = false;
            if (!_isStale)
            {
                return;
            }

            _isStale = false;
            _lastPublish = Stopwatch.GetTimestamp();
            _snapshot = _catalog.ToArray();
            Interlocked.Increment(ref _version);
        }

        Raise();
    }

    private void OnWorkChanged()
    {
        if (Volatile.Read(ref _sinceTidying) > _options.ManyFiles && _tracker.IsIdle && Interlocked.Exchange(ref _sinceTidying, 0) > 0)
        {
            ThreadPool.QueueUserWorkItem(_ => _options.GiveMemoryBack());
        }

        Raise();
    }

    /// <summary>The last things to do before the index calls itself up to date.</summary>
    private void BeforeIdle()
    {
        PublishNow();
        ScrubWhenDue();
    }

    /// <summary>
    /// A deleted file's words are only marked as gone in the full-text table. When nothing else is waiting they are
    /// cleared out for good, so the text of a deleted document cannot be read out of the database file.
    /// </summary>
    private void ScrubWhenDue()
    {
        if (!_tracker.IsIdle || _stop.IsCancellationRequested || _writer is not { Database.HasLeftoverWords: true } writer)
        {
            return;
        }

        var last = Interlocked.Read(ref _lastScrub);
        if ((last != 0 && Stopwatch.GetElapsedTime(last) < _options.ScrubInterval) || Interlocked.Exchange(ref _isScrubbing, 1) == 1)
        {
            return;
        }

        Interlocked.Exchange(ref _lastScrub, Stopwatch.GetTimestamp());
        _tracker.Begin();
        writer.Scrub(() =>
        {
            Interlocked.Exchange(ref _isScrubbing, 0);
            _tracker.End();
        });
    }

    private void Raise()
    {
        // When the listeners are still busy with the last one, one more is enough, however many changes there have been.
        if (Interlocked.Increment(ref _raising) > 1)
        {
            return;
        }

        ThreadPool.QueueUserWorkItem(_ =>
        {
            int seen;
            do
            {
                seen = Volatile.Read(ref _raising);
                try
                {
                    Changed?.Invoke(this, EventArgs.Empty);
                }
#pragma warning disable CA1031 // An error in a listener is not an error in the index.
                catch (Exception e)
#pragma warning restore CA1031
                {
                    _log.Write("En lytter fejlede.", e);
                }
            }
            while (Interlocked.CompareExchange(ref _raising, 0, seen) != seen);
        });
    }
}
