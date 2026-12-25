using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.Data.Sqlite;

namespace Stifinder.Core.Indexing;

/// <summary>One change to the database.</summary>
/// <param name="Write">Runs inside a transaction together with others.</param>
/// <param name="Saved">Runs afterwards. False when the change could not be saved.</param>
internal sealed record DatabaseChange(Action<IndexDatabase> Write, Action<bool> Saved);

/// <summary>
/// The only thread that writes to the database. Collects changes into larger transactions, because each transaction
/// costs about the same whether it holds one file or a hundred.
/// </summary>
internal sealed class DatabaseWriter(string databasePath, IndexDatabase database, IndexLog log, Func<bool> moreIsComing, Action damaged) : IDisposable
{
    private const int LargestBatch = 200;
    private static readonly TimeSpan LongestBatch = TimeSpan.FromMilliseconds(250);

    private static readonly DatabaseChange StartOverMark = new(_ => { }, _ => { });
    private static readonly Action<IndexDatabase> ScrubMark = _ => { };

    private readonly BlockingCollection<DatabaseChange> _changes = new(new ConcurrentQueue<DatabaseChange>());
    private Thread? _thread;
    private volatile IndexDatabase _database = database;
    private int _isDamaged;

    /// <summary>For reading. Can be replaced by a new one when everything starts over.</summary>
    public IndexDatabase Database => _database;

    public void Start()
    {
        _thread = new Thread(Run) { Name = "Stifinder: gemmer", IsBackground = true, Priority = ThreadPriority.BelowNormal };
        _thread.Start();
    }

    /// <summary>Never waits, so it can be called while holding a lock. That keeps the changes in the order they happened.</summary>
    public void Add(DatabaseChange change)
    {
        try
        {
            _changes.Add(change);
        }
        catch (InvalidOperationException)
        {
            change.Saved(false); // closing
        }
    }

    /// <summary>Throws the whole database away. Changes added before this are lost, changes added after go into the new one.</summary>
    public void StartOver() => Add(StartOverMark);

    /// <summary>
    /// Clears the words of removed texts out of the file, after what is already waiting. See <see cref="IndexDatabase.ScrubWords"/>.
    /// </summary>
    public void Scrub(Action done) => Add(new DatabaseChange(ScrubMark, _ => done()));

    /// <summary>Something else found damage, for example a search.</summary>
    public void ReportDamage()
    {
        if (Interlocked.Exchange(ref _isDamaged, 1) == 0)
        {
            log.Write("Databasen er ødelagt og bygges op igen.");
            damaged();
        }
    }

    /// <summary>Saves what is waiting and closes.</summary>
    public void Stop(TimeSpan patience)
    {
        _changes.CompleteAdding();
        if (_thread?.Join(patience) != false)
        {
            _database.Dispose();
        }
    }

    public void Dispose() => _changes.Dispose();

    private void Run()
    {
        var batch = new List<DatabaseChange>();
        foreach (var first in _changes.GetConsumingEnumerable())
        {
            var next = first;
            var clock = Stopwatch.StartNew();
            var startOver = false;
            DatabaseChange? scrub = null;
            do
            {
                if (next == StartOverMark)
                {
                    startOver = true;
                    break;
                }

                if (next.Write == ScrubMark)
                {
                    scrub = next;
                    break;
                }

                batch.Add(next);
            }
            while (batch.Count < LargestBatch && _changes.TryTake(out next!, TimeLeft(clock)));

            if (batch.Count > 0)
            {
                Save(batch);
                batch.Clear();
            }

            if (startOver)
            {
                Replace();
            }

            if (scrub is not null)
            {
                Scrub();
                scrub.Saved(true);
            }
        }
    }

    private int TimeLeft(Stopwatch clock) =>
        moreIsComing() ? (int)Math.Max(0, (LongestBatch - clock.Elapsed).TotalMilliseconds) : 0;

    private void Save(List<DatabaseChange> batch)
    {
        var saved = false;
        if (Volatile.Read(ref _isDamaged) == 0)
        {
            try
            {
                _database.Write(() => batch.ForEach(change => change.Write(_database)));
                saved = true;
            }
            catch (SqliteException e) when (IndexDatabase.IsDamage(e))
            {
                ReportDamage();
            }
            catch (Exception e) when (e is SqliteException or InvalidOperationException or IOException)
            {
                log.Write("Kunne ikke gemme i databasen.", e); // a full disk, most likely
            }
        }

        foreach (var change in batch)
        {
            change.Saved(saved);
        }
    }

    private void Scrub()
    {
        if (Volatile.Read(ref _isDamaged) == 1)
        {
            return;
        }

        try
        {
            _database.ScrubWords();
        }
        catch (SqliteException e) when (IndexDatabase.IsDamage(e))
        {
            ReportDamage();
        }
        catch (Exception e) when (e is SqliteException or InvalidOperationException or IOException)
        {
            log.Write("Kunne ikke rydde ord fra slettede filer ud af databasen.", e);
        }
    }

    private void Replace()
    {
        var old = _database;
        old.Dispose();
        try
        {
            if (Volatile.Read(ref _isDamaged) == 1)
            {
                IndexDatabase.SetAside(databasePath);
            }
            else
            {
                IndexDatabase.Delete(databasePath);
            }

            _database = IndexDatabase.Open(databasePath);
            Volatile.Write(ref _isDamaged, 0);
        }
        catch (Exception e) when (e is SqliteException or IOException or UnauthorizedAccessException)
        {
            log.Write("Kunne ikke lave en ny database.", e);
        }
    }
}
