using System.Diagnostics;

namespace Stifinder.Core.Indexing;

/// <summary>Which folders to look at, and what to leave out.</summary>
internal sealed record ScanScope(IReadOnlyList<string> Roots, ScanRules Rules)
{
    /// <summary>The nearest one, for a folder the user has chosen can lie in a part of another one that is left out.</summary>
    public string? RootOf(string path) => Roots.Where(root => PathText.IsUnder(path, root)).MaxBy(root => root.Length);
}

/// <summary>
/// The one thread that looks at the disk. It scans everything when asked to, and otherwise collects what Windows
/// reports until it has been quiet for a moment.
/// </summary>
internal sealed class DiskWatch(
    IndexerOptions options,
    WorkTracker tracker,
    IndexLog log,
    Func<ScanScope> readScope,
    Action<ScanScope, bool> scanAll,
    Action<ScanScope, IReadOnlyList<PathChange>> scanSome) : IDisposable
{
    /// <summary>With more changes than this it is quicker to look at everything.</summary>
    private const int MostChanges = 20_000;

    /// <summary>A file that has changed this many times in a row is one a program keeps writing to.</summary>
    private const int BusyAfter = 5;

    private readonly object _gate = new();
    private readonly Dictionary<string, PathChange> _changes = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<PathChange> _renames = [];
    private readonly Dictionary<string, BusyFile> _busy = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, FolderWatcher> _watchers = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Those that have missed something since the last full scan.</summary>
    private readonly HashSet<FolderWatcher> _lost = [];

    /// <summary>Those the scan that has begun makes up for. They are made anew, because some errors stop them for good.</summary>
    private readonly List<FolderWatcher> _forgotten = [];

    private Thread? _thread;
    private CancellationToken _stop;
    private volatile ScanScope? _scope;
    private TaskCompletionSource? _fullScan;
    private bool _startOver;
    private long _firstChange;
    private long _lastChange;
    private long _firstLoss;
    private long _lastLoss;
    private bool _isStopped;

    private sealed class BusyFile
    {
        public int Times { get; set; }

        public long Last { get; set; }

        public bool IsWaiting { get; set; }
    }

    public void Start(CancellationToken stop)
    {
        _stop = stop;
        _thread = new Thread(Run) { Name = "Stifinder: mapper", IsBackground = true, Priority = ThreadPriority.BelowNormal };
        _thread.Start();
    }

    /// <summary>Completes when all folders have been looked at. Requests that come while one is waiting share it.</summary>
    public Task RequestFullScan(bool startOver)
    {
        lock (_gate)
        {
            if (_isStopped)
            {
                return Task.FromCanceled(new CancellationToken(canceled: true));
            }

            _startOver |= startOver;
            if (_fullScan is null)
            {
                _fullScan = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                tracker.Begin();
            }

            Monitor.PulseAll(_gate);
            return _fullScan.Task;
        }
    }

    public void Stop(TimeSpan patience)
    {
        lock (_gate)
        {
            _isStopped = true;
            _fullScan?.TrySetCanceled(CancellationToken.None);
            Monitor.PulseAll(_gate);
        }

        _thread?.Join(patience);
        Dispose();
    }

    public void Dispose()
    {
        List<FolderWatcher> watchers;
        lock (_gate)
        {
            watchers = [.. _watchers.Values];
            _watchers.Clear();
        }

        watchers.ForEach(watcher => watcher.Dispose());
    }

    private void Run()
    {
        while (WaitForWork(out var fullScan, out var startOver, out var changes))
        {
            try
            {
                if (fullScan is null)
                {
                    scanSome(_scope!, changes);
                }
                else
                {
                    var scope = readScope();
                    _scope = scope;
                    Listen(scope); // before the scan, so nothing slips through while it runs
                    scanAll(scope, startOver);
                }

                fullScan?.TrySetResult();
            }
            catch (OperationCanceledException)
            {
                fullScan?.TrySetCanceled(CancellationToken.None);
            }
#pragma warning disable CA1031 // The watching has to go on whatever happens in one round.
            catch (Exception e)
#pragma warning restore CA1031
            {
                log.Write("Gennemgangen af mapperne gik galt.", e);
                fullScan?.TrySetException(e);
                _ = fullScan?.Task.Exception; // nobody may be waiting for it
            }

            tracker.End();
        }
    }

    private bool WaitForWork(out TaskCompletionSource? fullScan, out bool startOver, out IReadOnlyList<PathChange> changes)
    {
        fullScan = null;
        startOver = false;
        changes = [];
        lock (_gate)
        {
            while (!_isStopped && !_stop.IsCancellationRequested)
            {
                if (_lost.Count > 0 && TimeUntilRecovery() == TimeSpan.Zero)
                {
                    _ = RequestFullScan(startOver: false);
                }

                if (_fullScan is not null)
                {
                    fullScan = _fullScan;
                    startOver = _startOver;
                    _fullScan = null;
                    _startOver = false;
                    if (TakeChanges().Count > 0)
                    {
                        tracker.End(); // the scan sees them too
                    }

                    if (_lost.Count > 0)
                    {
                        _forgotten.AddRange(_lost);
                        _lost.Clear();
                        tracker.End();
                    }

                    return true;
                }

                ReleaseBusy();
                var wait = TimeUntilDue();
                if (wait == TimeSpan.Zero)
                {
                    changes = TakeChanges();
                    return true;
                }

                if (wait is { } time)
                {
                    Monitor.Wait(_gate, time);
                }
                else
                {
                    Monitor.Wait(_gate);
                }
            }

            return false;
        }
    }

    /// <summary>Null when there is nothing to wait for.</summary>
    private TimeSpan? TimeUntilDue()
    {
        TimeSpan? wait = _lost.Count > 0 ? TimeUntilRecovery() : null;
        if (_changes.Count > 0)
        {
            var left = TimeLeft(options.WatchDelay, _lastChange, options.LongestWatchDelay, _firstChange);
            wait = wait is null || left < wait ? left : wait;
        }

        foreach (var busy in _busy.Values.Where(busy => busy.IsWaiting))
        {
            var left = options.BusyFileDelay - Stopwatch.GetElapsedTime(busy.Last);
            wait = wait is null || left < wait ? (left > TimeSpan.Zero ? left : TimeSpan.FromMilliseconds(1)) : wait;
        }

        return wait;
    }

    /// <summary>
    /// When Windows loses count, a lot is going on, such as a program being installed. Looking at everything can wait until it is over.
    /// </summary>
    private TimeSpan TimeUntilRecovery() => TimeLeft(options.WatchDelay * 2, _lastLoss, options.LongestWatchDelay * 5, _firstLoss);

    private static TimeSpan TimeLeft(TimeSpan quiet, long last, TimeSpan longest, long first)
    {
        var untilQuiet = quiet - Stopwatch.GetElapsedTime(last);
        var untilLongest = longest - Stopwatch.GetElapsedTime(first);
        var left = untilQuiet < untilLongest ? untilQuiet : untilLongest;
        return left > TimeSpan.Zero ? left : TimeSpan.Zero;
    }

    private List<PathChange> TakeChanges()
    {
        const int FewFiles = 500; // many at once is a copy or a build, and not a program that writes to its log
        if (_changes.Count < FewFiles)
        {
            foreach (var change in _changes.Values.Where(change => !change.IsDeep))
            {
                if (!_busy.TryGetValue(change.Path, out var busy))
                {
                    _busy[change.Path] = busy = new BusyFile();
                }

                busy.Times++;
                busy.Last = Stopwatch.GetTimestamp();
            }
        }

        var changes = _changes.Values.Concat(_renames).ToList();
        _changes.Clear();
        _renames.Clear();
        return changes;
    }

    private void OnChanged(PathChange change)
    {
        var scope = _scope;
        if (scope is null)
        {
            return;
        }

        var isWanted = IsWanted(scope, change.Path);
        var oldIsWanted = change.OldPath is not null && IsWanted(scope, change.OldPath);
        if (!isWanted && !oldIsWanted)
        {
            return;
        }

        lock (_gate)
        {
            if (_isStopped || (!change.IsDeep && Postpone(change.Path)))
            {
                return;
            }

            var wasEmpty = _changes.Count == 0;
            if (isWanted)
            {
                Remember(change.Path, change.IsDeep);
            }

            if (oldIsWanted)
            {
                Remember(change.OldPath!, isDeep: true);
            }

            if (isWanted && oldIsWanted)
            {
                _renames.Add(change);
            }

            _lastChange = Stopwatch.GetTimestamp();
            if (wasEmpty)
            {
                _firstChange = _lastChange;
                tracker.Begin();
                Monitor.PulseAll(_gate);
            }

            if (_changes.Count > MostChanges)
            {
                _ = RequestFullScan(startOver: false);
            }
        }
    }

    private void Remember(string path, bool isDeep) =>
        _changes[path] = new PathChange(path, isDeep || (_changes.TryGetValue(path, out var known) && known.IsDeep));

    /// <summary>Quick and without touching the disk. The thorough answer comes later, from <see cref="PathProbe"/>.</summary>
    private static bool IsWanted(ScanScope scope, string path) =>
        scope.RootOf(path) is { } root && !scope.Rules.SkipsByName(path, root) && !scope.Rules.IsExcluded(path) && !ScanRules.SkipsFile(Path.GetFileName(path), default);

    /// <summary>True when a program keeps writing to the file, so it is enough to look at it now and then.</summary>
    private bool Postpone(string path)
    {
        if (!_busy.TryGetValue(path, out var busy) || busy.Times < BusyAfter || Stopwatch.GetElapsedTime(busy.Last) >= options.BusyFileDelay)
        {
            return false;
        }

        busy.IsWaiting = true;
        Monitor.PulseAll(_gate); // the thread has to know when to wake up
        return true;
    }

    /// <summary>Lets the postponed files through when their time has come.</summary>
    private void ReleaseBusy()
    {
        foreach (var (path, busy) in _busy.ToList())
        {
            if (Stopwatch.GetElapsedTime(busy.Last) < options.BusyFileDelay)
            {
                continue;
            }

            if (busy.IsWaiting)
            {
                busy.IsWaiting = false;
                if (_changes.Count == 0)
                {
                    tracker.Begin();
                    _firstChange = _lastChange = Stopwatch.GetTimestamp();
                }

                Remember(path, isDeep: false);
            }
            else
            {
                _busy.Remove(path);
            }
        }
    }

    private void Listen(ScanScope scope)
    {
        List<FolderWatcher> old;
        lock (_gate)
        {
            old = [.. _watchers.Values.Where(watcher => _forgotten.Contains(watcher) || !scope.Roots.Contains(watcher.Root, StringComparer.OrdinalIgnoreCase))];
            old.ForEach(watcher => _watchers.Remove(watcher.Root));
            _forgotten.Clear();
        }

        old.ForEach(watcher => watcher.Dispose());
        foreach (var root in scope.Roots)
        {
            lock (_gate)
            {
                if (_isStopped || _watchers.ContainsKey(root) || !Directory.Exists(root))
                {
                    continue;
                }
            }

            try
            {
                var watcher = new FolderWatcher(root, options.WatchBuffer, OnChanged, OnLost);
                lock (_gate)
                {
                    _watchers[root] = watcher;
                }
            }
            catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
            {
                log.Write("Mappen kan ikke overvåges. Ændringer ses ved næste gennemgang.", e, root);
            }
        }
    }

    private void OnLost(FolderWatcher watcher)
    {
        lock (_gate)
        {
            if (_isStopped)
            {
                return;
            }

            _lastLoss = Stopwatch.GetTimestamp();
            if (_lost.Count == 0)
            {
                _firstLoss = _lastLoss;
                tracker.Begin();
                log.Write("Windows nåede ikke at fortælle om alle ændringer. Mapperne gennemgås igen.");
            }

            _lost.Add(watcher);
            Monitor.PulseAll(_gate);
        }
    }
}
