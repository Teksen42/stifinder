using System.ComponentModel;
using System.Diagnostics;

namespace Stifinder.Core.Indexing;

/// <summary>
/// One reading process (see <see cref="ReadingWorker"/>) and the pipes to it. Whoever starts it decides how many there
/// are, and when one has had long enough.
/// </summary>
internal sealed class ReadingProcess : IDisposable
{
    private readonly Process _process;
    private int _isStopped;

    private ReadingProcess(Process process)
    {
        _process = process;
        Id = process.Id;
        Input = process.StandardInput.BaseStream;
        Output = process.StandardOutput.BaseStream;
    }

    public int Id { get; }

    public Stream Input { get; }

    public Stream Output { get; }

    public int Reads { get; set; }

    public long LastUsed { get; set; } = Stopwatch.GetTimestamp();

    public bool IsAlive
    {
        get
        {
            try
            {
                return Volatile.Read(ref _isStopped) == 0 && !_process.HasExited;
            }
            catch (Exception e) when (e is InvalidOperationException or Win32Exception)
            {
                return false;
            }
        }
    }

    /// <param name="program">The program file that becomes a reading process when started with <see cref="ReadingWorker.Argument"/>.</param>
    /// <param name="fence">Puts the process in a job, before it is asked for anything.</param>
    /// <exception cref="Win32Exception">Windows will not start it.</exception>
    public static ReadingProcess Start(string program, ProcessPriorityClass priority, Action<Process> fence)
    {
        var info = new ProcessStartInfo(program)
        {
            ArgumentList = { ReadingWorker.Argument },
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = Environment.SystemDirectory, // not a folder with the user's files in it
        };

        // What the reading process has no use for is not handed to it.
        foreach (var name in (string[])["ANTHROPIC_API_KEY", "ANTHROPIC_AUTH_TOKEN"])
        {
            info.Environment.Remove(name);
        }

        var process = Process.Start(info) ?? throw new InvalidOperationException("No process.");
        try
        {
            fence(process);
            process.PriorityClass = priority;
            process.ErrorDataReceived += (_, _) => { }; // read and thrown away, so the process never waits for us to listen
            process.BeginErrorReadLine();
            return new ReadingProcess(process);
        }
        catch
        {
            Stop(process);
            process.Dispose();
            throw;
        }
    }

    public void Kill()
    {
        if (Interlocked.Exchange(ref _isStopped, 1) == 0)
        {
            Stop(_process);
        }
    }

    public void Dispose()
    {
        Kill();
        _process.Dispose();
    }

    /// <summary>For a process that has already been stopped, by closing the job it was in.</summary>
    public void LetGo()
    {
        Volatile.Write(ref _isStopped, 1);
        _process.Dispose();
    }

    private static void Stop(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception or NotSupportedException or AggregateException)
        {
            // It has already stopped.
        }
    }
}
