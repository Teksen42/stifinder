using System.Diagnostics;
using Stifinder.Core.Drawing;
using Stifinder.Core.Indexing;

namespace Stifinder.Preview.Tests.Drawing;

/// <summary>Drawing processes for tests: this test program itself, started once more.</summary>
internal static class Drawings
{
    public static DrawingHost Host(DrawingLimits? limits = null) => new(ReadingWorker.ProgramForThisProcess(), limits ?? DrawingLimits.Usual);

    public static async Task WaitUntilGoneAsync(int process)
    {
        var clock = Stopwatch.StartNew();
        while (IsRunning(process) && clock.Elapsed < TimeSpan.FromSeconds(30))
        {
            await Task.Delay(25);
        }

        Assert.False(IsRunning(process), "Processen kører stadig.");
    }

    public static bool IsRunning(int process)
    {
        try
        {
            using var found = Process.GetProcessById(process);
            using var self = Process.GetCurrentProcess();
            return !found.HasExited && found.ProcessName == self.ProcessName;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException)
        {
            return false;
        }
    }

    public static void Kill(int process)
    {
        using var found = Process.GetProcessById(process);
        found.Kill();
        found.WaitForExit();
    }
}
