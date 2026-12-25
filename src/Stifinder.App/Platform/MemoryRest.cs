using System.Windows;
using System.Windows.Threading;

namespace Stifinder.App.Platform;

/// <summary>
/// The program stays open all day, mostly behind other windows. Searching and looking around leaves a lot behind that
/// .NET keeps until it needs the room, so it is given back to Windows when the user has gone on to something else. So is
/// what reading new files leaves behind while nobody looks.
/// </summary>
internal sealed class MemoryRest
{
    private readonly DispatcherTimer _patience;
    private readonly long _worthwhile;
    private readonly Func<long> _allocated;
    private readonly Action _giveBack;
    private long _allocatedThen;

    /// <param name="patience">How long the user has to be away. Giving back takes a moment, and nobody should wait for it.</param>
    /// <param name="worthwhile">How many bytes must have been used since last time.</param>
    /// <param name="allocated">How many bytes have been used since the start.</param>
    internal MemoryRest(TimeSpan patience, long worthwhile, Func<long> allocated, Action giveBack)
    {
        _allocated = allocated;
        _worthwhile = worthwhile;
        _giveBack = giveBack;
        _patience = new DispatcherTimer(DispatcherPriority.Background) { Interval = patience };
        _patience.Tick += (_, _) => GiveBack();
    }

    public static void Watch(Window window)
    {
        var rest = new MemoryRest(TimeSpan.FromSeconds(20), 32 * 1024 * 1024, () => GC.GetTotalAllocatedBytes(), () =>
            ThreadPool.QueueUserWorkItem(_ => GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true)));
        window.Deactivated += (_, _) => rest.UserLeft();
        window.Activated += (_, _) => rest.UserCame();
        rest.UserLeft(); // it may have been started with Windows, and then nobody has come yet
    }

    internal void UserLeft() => _patience.Start();

    internal void UserCame() => _patience.Stop();

    private void GiveBack()
    {
        var allocated = _allocated();
        if (allocated - _allocatedThen >= _worthwhile)
        {
            _allocatedThen = allocated;
            _giveBack();
        }
    }
}
