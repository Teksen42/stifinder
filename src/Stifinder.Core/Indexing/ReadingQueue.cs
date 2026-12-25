namespace Stifinder.Core.Indexing;

/// <summary>One file to read. The number tells whether the answer is still wanted when it comes.</summary>
/// <param name="IsPicture">Text recognition: slow, so it waits until all other text has been read.</param>
/// <param name="IsSuspect">The program crashed while this was being read. It is read alone, so it cannot put the blame on others.</param>
internal sealed record ReadingJob(long Number, long FileId, string Path, FileReader Reader, DateTime ModifiedUtc, bool IsPicture, bool IsSuspect)
{
    public bool IsSlow => IsPicture || IsSuspect;
}

/// <summary>The files that wait to be read: the user's documents before code, the newest first, and pictures last.</summary>
internal sealed class ReadingQueue(WorkTracker tracker, Func<bool> isBatteryLow, TimeSpan batteryCheckInterval)
{
    private readonly object _gate = new();
    private readonly PriorityQueue<ReadingJob, (int Rank, long Age)> _text = new();
    private readonly PriorityQueue<ReadingJob, (int Rank, long Age)> _slow = new();
    private int _suspectsRunning;
    private int _slowRunning;
    private bool _isClosed;

    public bool HasText
    {
        get
        {
            lock (_gate)
            {
                return _text.Count > 0;
            }
        }
    }

    /// <summary>The job has been counted by the caller: as work for text, as a waiting picture for the slow ones.</summary>
    public void Add(IEnumerable<ReadingJob> jobs)
    {
        lock (_gate)
        {
            foreach (var job in jobs)
            {
                var rank = job.IsSuspect || job.Reader == FileReader.Pdf ? 0 : job.Reader is FileReader.Code or FileReader.Picture ? 2 : 1;
                (job.IsSlow ? _slow : _text).Enqueue(job, (job.IsSlow ? rank : rank / 2, -job.ModifiedUtc.Ticks));
            }

            Monitor.PulseAll(_gate);
        }
    }

    /// <summary>Waits for a file. Null when the program is closing.</summary>
    public ReadingJob? TakeText()
    {
        lock (_gate)
        {
            while (!_isClosed)
            {
                if (_text.TryDequeue(out var job, out _))
                {
                    if (_text.Count == 0)
                    {
                        Monitor.PulseAll(_gate); // now the pictures may begin
                    }

                    return job;
                }

                Monitor.Wait(_gate);
            }

            return null;
        }
    }

    /// <summary>Waits until there is nothing else to read, and until there is power enough.</summary>
    public ReadingJob? TakeSlow()
    {
        while (true)
        {
            lock (_gate)
            {
                while (!_isClosed && !CanTakeSlow)
                {
                    Monitor.Wait(_gate);
                }

                if (_isClosed)
                {
                    return null;
                }
            }

            // Not inside the lock: the tracker may call out to others, and they may be waiting for this queue.
            var isLow = isBatteryLow();
            tracker.PauseChanged(isLow);
            ReadingJob job;
            lock (_gate)
            {
                if (isLow && !_isClosed)
                {
                    Monitor.Wait(_gate, batteryCheckInterval);
                    continue;
                }

                if (_isClosed || !CanTakeSlow)
                {
                    continue;
                }

                job = _slow.Dequeue();
                _slowRunning++;
                _suspectsRunning += job.IsSuspect ? 1 : 0;
            }

            tracker.PictureStarts();
            return job;
        }
    }

    private bool CanTakeSlow => _slow.Count > 0 && _text.Count == 0 && _suspectsRunning == 0 && !(_slow.Peek().IsSuspect && _slowRunning > 0);

    public void SlowDone(ReadingJob job)
    {
        lock (_gate)
        {
            _slowRunning--;
            _suspectsRunning -= job.IsSuspect ? 1 : 0;
            Monitor.PulseAll(_gate);
        }
    }

    public void Close()
    {
        lock (_gate)
        {
            _isClosed = true;
            Monitor.PulseAll(_gate);
        }
    }
}
