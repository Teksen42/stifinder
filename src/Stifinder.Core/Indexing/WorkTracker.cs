namespace Stifinder.Core.Indexing;

/// <summary>
/// Counts work that is not done yet, so "is it finished?" has one answer. Every piece of work is counted before the
/// piece that led to it is counted off, which is why the count only reaches zero when there really is nothing left.
/// </summary>
/// <param name="beforeIdle">Runs before the work is called finished, so the last changes are visible by then.</param>
internal sealed class WorkTracker(Action beforeIdle, Action changed)
{
    private readonly Lock _gate = new();
    private int _active;
    private int _waitingPictures;
    private bool _picturesPaused;
    private bool _wasIdle = true;
    private bool _isStopped;
    private TaskCompletionSource? _idle;

    public bool IsIdle
    {
        get
        {
            lock (_gate)
            {
                return IsIdleNow;
            }
        }
    }

    // On low battery the pictures wait for a charger. That can take hours, and nobody should wait for that.
    private bool IsIdleNow => _active == 0 && (_waitingPictures == 0 || _picturesPaused);

    public void Begin(int count = 1) => Change(count, 0);

    public void End(int count = 1) => Change(-count, 0);

    public void PictureWaits() => Change(0, 1);

    public void PictureStarts() => Change(1, -1);

    public void PauseChanged(bool paused)
    {
        lock (_gate)
        {
            if (_picturesPaused == paused)
            {
                return;
            }

            _picturesPaused = paused;
        }

        Change(0, 0);
    }

    public Task WaitAsync()
    {
        lock (_gate)
        {
            if (IsIdleNow && _wasIdle)
            {
                return Task.CompletedTask;
            }

            if (_isStopped)
            {
                return Task.FromCanceled(new CancellationToken(canceled: true));
            }

            _idle ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            return _idle.Task;
        }
    }

    /// <summary>Nothing more will be done. Nobody is left waiting.</summary>
    public void Stop()
    {
        lock (_gate)
        {
            _isStopped = true;
            _idle?.TrySetCanceled();
            _idle = null;
        }
    }

    private void Change(int active, int pictures)
    {
        bool started;
        lock (_gate)
        {
            _active += active;
            _waitingPictures += pictures;
            if (!IsIdleNow)
            {
                started = _wasIdle;
                _wasIdle = false;
            }
            else if (_wasIdle)
            {
                return;
            }
            else
            {
                started = false;
            }
        }

        if (started)
        {
            changed();
        }

        TryFinish();
    }

    private void TryFinish()
    {
        lock (_gate)
        {
            if (!IsIdleNow || _wasIdle)
            {
                return;
            }
        }

        beforeIdle();
        TaskCompletionSource? idle;
        lock (_gate)
        {
            if (!IsIdleNow || _wasIdle)
            {
                return; // new work came, or another thread was first
            }

            _wasIdle = true;
            idle = _idle;
            _idle = null;
        }

        changed();
        idle?.TrySetResult();
    }
}
