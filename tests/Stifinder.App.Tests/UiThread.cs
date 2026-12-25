using System.Runtime.ExceptionServices;
using System.Windows.Threading;

namespace Stifinder.App.Tests;

/// <summary>Runs a test on a thread with a dispatcher, so awaits come back to the same thread as in the window.</summary>
internal static class UiThread
{
    public static void Run(Func<Task> test)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            var dispatcher = Dispatcher.CurrentDispatcher;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
            _ = dispatcher.InvokeAsync(async () =>
            {
                try
                {
                    await test().WaitAsync(TimeSpan.FromSeconds(20));
                }
                catch (Exception e)
                {
                    failure = e;
                }

                dispatcher.BeginInvokeShutdown(DispatcherPriority.Send);
            });
            Dispatcher.Run();
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null)
        {
            ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }
}
