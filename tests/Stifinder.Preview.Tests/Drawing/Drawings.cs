using System.Diagnostics;
using Stifinder.Core.Drawing;
using Stifinder.Core.Indexing;

namespace Stifinder.Preview.Tests.Drawing;

/// <summary>Drawing processes for tests: this test program itself, started once more.</summary>
internal static class Drawings
{
    public static DrawingHost Host(DrawingLimits? limits = null) => new(ReadingWorker.ProgramForThisProcess(), limits ?? DrawingLimits.Usual);

    /// <summary>
    /// The program waits four seconds for Windows to tell about a sound. The first answer can take longer than that on a
    /// busy computer, so it is asked again, as a user would by choosing the file once more.
    /// </summary>
    public static async Task<T> AskUntilAnsweredAsync<T>(Func<Task<T>> ask, Func<T, bool> isAnswered)
    {
        const int Most = 5;
        for (var attempt = 1; ; attempt++)
        {
            var answer = await ask();
            if (isAnswered(answer) || attempt == Most)
            {
                return answer;
            }
        }
    }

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
