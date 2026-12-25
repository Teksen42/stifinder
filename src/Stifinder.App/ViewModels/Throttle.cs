namespace Stifinder.App.ViewModels;

/// <summary>
/// Turns many changes into few updates. The first change starts the wait, and the ones that come meanwhile ride along.
/// The update runs on another thread than the change.
/// </summary>
internal sealed class Throttle(TimeSpan pause, Action update)
{
    private int _waiting;

    public void Changed()
    {
        if (Interlocked.Exchange(ref _waiting, 1) == 0)
        {
            _ = WaitAndUpdateAsync();
        }
    }

    private async Task WaitAndUpdateAsync()
    {
        await Task.Delay(pause).ConfigureAwait(false);
        Interlocked.Exchange(ref _waiting, 0);
        update();
    }
}
