using System.Diagnostics;

namespace Stifinder.Core.Indexing;

/// <summary>
/// A few quiet threads that read files. A file that takes too long is given up on: its thread is left to itself and a
/// new one takes its place, because .NET cannot stop a thread from outside.
/// </summary>
/// <param name="take">Waits for the next job. Null ends the thread.</param>
/// <param name="done">Gets the answer, or null when the file took too long.</param>
internal sealed class ReadingPool<TAnswer>(
    string name,
    ThreadPriority priority,
    TimeSpan timeout,
    Func<ReadingJob?> take,
    Func<ReadingJob, CancellationToken, TAnswer> read,
    Action<ReadingJob, TAnswer?> done) : IDisposable
    where TAnswer : class
{
    // The parsers recurse, and a hostile file recurses deeply.
    private const int StackSize = 16 * 1024 * 1024;

    private readonly Lock _gate = new();
    private readonly List<Worker> _workers = [];
    private readonly CancellationTokenSource _stop = new();
    private Timer? _watch;

    public void Start(int threads)
    {
        lock (_gate)
        {
            for (var i = 0; i < threads; i++)
            {
                Add();
            }
        }

        var interval = TimeSpan.FromMilliseconds(Math.Clamp(timeout.TotalMilliseconds / 10, 20, 1000));
        _watch = new Timer(_ => GiveUpOnStuck(), null, interval, interval);
    }

    /// <summary>Asks the threads to stop and waits a moment for them. A thread that will not stop does not keep the program alive.</summary>
    public void Stop(TimeSpan patience)
    {
        _stop.Cancel();
        _watch?.Dispose();
        List<Worker> workers;
        lock (_gate)
        {
            workers = [.. _workers];
        }

        var clock = Stopwatch.StartNew();
        foreach (var worker in workers)
        {
            var left = patience - clock.Elapsed;
            worker.Thread.Join(left > TimeSpan.Zero ? left : TimeSpan.Zero);
        }
    }

    public void Dispose()
    {
        _watch?.Dispose();
        _stop.Dispose();
    }

    private void Add()
    {
        var worker = new Worker();
        worker.Thread = new Thread(() => Run(worker), StackSize) { Name = name, IsBackground = true, Priority = priority };
        _workers.Add(worker);
        worker.Thread.Start();
    }

    private void Run(Worker worker)
    {
        while (!_stop.IsCancellationRequested && take() is { } job)
        {
            using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
            lock (worker)
            {
                worker.Job = job;
                worker.Cancellation = cancellation;
                worker.Started = Stopwatch.GetTimestamp();
            }

            TAnswer answer;
            try
            {
                answer = read(job, cancellation.Token);
            }
            finally
            {
                lock (worker)
                {
                    worker.Job = null;
                    worker.Cancellation = null;
                }
            }

            if (worker.IsReplaced)
            {
                return; // too late, somebody else has taken over
            }

            done(job, answer);
        }
    }

    private void GiveUpOnStuck()
    {
        List<Worker> workers;
        lock (_gate)
        {
            workers = [.. _workers];
        }

        foreach (var worker in workers)
        {
            ReadingJob? job;
            CancellationTokenSource? cancellation;
            lock (worker)
            {
                job = worker.Job;
                cancellation = worker.Cancellation;
                if (job is null || worker.IsReplaced || Stopwatch.GetElapsedTime(worker.Started) < timeout)
                {
                    continue;
                }

                worker.IsReplaced = true;
            }

            try
            {
                cancellation?.Cancel();
                worker.Thread.Priority = ThreadPriority.Lowest;
            }
            catch (Exception e) when (e is ObjectDisposedException or ThreadStateException or AggregateException)
            {
                // It finished in the same moment.
            }

            lock (_gate)
            {
                _workers.Remove(worker);
                if (!_stop.IsCancellationRequested)
                {
                    Add();
                }
            }

            done(job, null);
        }
    }

    private sealed class Worker
    {
        private volatile bool _isReplaced;

        public Thread Thread { get; set; } = null!;

        public ReadingJob? Job { get; set; }

        public CancellationTokenSource? Cancellation { get; set; }

        public long Started { get; set; }

        public bool IsReplaced
        {
            get => _isReplaced;
            set => _isReplaced = value;
        }
    }
}
