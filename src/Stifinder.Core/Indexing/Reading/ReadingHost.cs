using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;

namespace Stifinder.Core.Indexing;

/// <summary>
/// Has files read in reading processes (see <see cref="ReadingWorker"/>) and gives the answers to the index.
/// <para>
/// A process reads one file at a time and is used again for the next. A file that takes too long gets its process
/// stopped, which also gives its memory back. Processes nobody has used for a while are closed, because the program
/// stays open all day.
/// </para>
/// </summary>
internal sealed class ReadingHost : IDisposable
{
    private const long Megabyte = 1024 * 1024;
    private const long ProcessMemory = 1536 * Megabyte;
    private const long JobMemory = 4096 * Megabyte;
    private const int MostProcesses = 12;
    private const int ReadsBeforeRenewal = 500;
    private const int Attempts = 2;
    private static readonly TimeSpan IdleTime = TimeSpan.FromSeconds(30);

    private readonly string _program;
    private readonly ConcurrentBag<Worker> _idle = [];
    private readonly Lock _gate = new();
    private readonly Timer _tidy;
    private ProcessJob? _job;
    private bool _triedJob;
    private bool _saidNoFence;
    private volatile bool _cannotStart;
    private volatile bool _isDisposed;

    /// <param name="program">The program file that becomes a reading process when started with <see cref="ReadingWorker.Argument"/>.</param>
    public ReadingHost(string program)
    {
        _program = program;
        _tidy = new Timer(_ => CloseIdle(), null, IdleTime, IdleTime);
    }

    /// <summary>Gets one line for the log. Set by the owner.</summary>
    public Action<string, Exception?> Log { get; set; } = (_, _) => { };

    public FileTextResult ReadText(string path, FileReader reader, ReadLimits limits, CancellationToken cancellationToken)
    {
        if (Ask(new ReadingRequest(IsPicture: false, path, reader, limits), cancellationToken) is not { } reply)
        {
            return FileText.Read(path, reader, limits, cancellationToken);
        }

        // Masked once more here. The reading process has done it, but it works on files made by strangers, and the
        // promise that no personal number reaches the index must not rest on it alone.
        return new FileTextResult(MaskedText.From(reply.Text, limits.MaxCharacters), reply.LooksScanned);
    }

    public MaskedText ReadPicture(string path, FileReader reader, ReadLimits limits, CancellationToken cancellationToken)
    {
        if (Ask(new ReadingRequest(IsPicture: true, path, reader, limits), cancellationToken) is not { } reply)
        {
            return reader == FileReader.Pdf ? PictureText.ReadPdf(path, limits, cancellationToken) : PictureText.ReadPicture(path, limits, cancellationToken);
        }

        return MaskedText.From(reply.Text, limits.MaxCharacters);
    }

    public void Dispose()
    {
        _isDisposed = true;
        _tidy.Dispose();
        while (_idle.TryTake(out var worker))
        {
            worker.Dispose();
        }

        lock (_gate)
        {
            _job?.Dispose(); // stops the ones that are in the middle of a file
            _job = null;
        }
    }

    /// <summary>Null when no reading process can be started here, and the file has to be read in the program itself.</summary>
    private ReadingReply? Ask(ReadingRequest request, CancellationToken cancellationToken)
    {
        // A process can also stop for reasons that have nothing to do with the file: it was closed from outside, or
        // another file took the memory. So the file gets one more go in a new process before it is written off.
        ReadingReply? reply = null;
        for (var attempt = 1; reply is null; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (_cannotStart || Take() is not { } worker)
            {
                return null;
            }

            try
            {
                // Given up on from outside: the process is stopped, and the wait below ends at once.
                using var stop = cancellationToken.Register(worker.Kill);
                ReadingProtocol.Write(worker.Input, request);
                reply = ReadingProtocol.ReadReply(worker.Output, request.Limits.MaxCharacters);
                Return(worker);
            }
            catch (Exception e) when (e is IOException or InvalidDataException or ObjectDisposedException or InvalidOperationException)
            {
                // It stopped in the middle of the file, by itself or because Windows held it to its limit of memory, or
                // it answered something that is not an answer. Either way this process is not used again.
                worker.Dispose();
                cancellationToken.ThrowIfCancellationRequested();
                if (attempt == Attempts || _isDisposed)
                {
                    throw new ReadingFailedException("LaeseprocesStoppede", 0);
                }
            }
        }

        return reply.Status switch
        {
            ReadingStatus.Read => reply,
            ReadingStatus.CloudOnly => throw new CloudOnlyException(),
            ReadingStatus.Passing => throw (reply.Error == nameof(DirectoryNotFoundException) ? new DirectoryNotFoundException()
                : reply.Error == nameof(FileNotFoundException) ? new FileNotFoundException()
                : new IOException(reply.Error, reply.HResult)),
            ReadingStatus.Encrypted => throw new ReadingFailedException(reply.Error, reply.HResult, isEncrypted: true),
            _ => throw new ReadingFailedException(reply.Error, reply.HResult),
        };
    }

    private Worker? Take()
    {
        while (_idle.TryTake(out var idle))
        {
            if (idle.IsAlive)
            {
                return idle;
            }

            idle.Dispose();
        }

        try
        {
            return Start();
        }
        catch (Exception e) when (e is Win32Exception or IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            if (!_isDisposed)
            {
                _cannotStart = true;
                Log("Læseprocessen kunne ikke startes. Filerne læses i programmet selv.", e);
            }

            return null;
        }
    }

    private Worker Start()
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        var info = new ProcessStartInfo(_program)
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
            Fence(process);
            process.PriorityClass = ProcessPriorityClass.BelowNormal;
            process.ErrorDataReceived += (_, _) => { }; // read and thrown away, so the process never waits for us to listen
            process.BeginErrorReadLine();
            return new Worker(process);
        }
        catch
        {
            Worker.Stop(process);
            process.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Puts the process in the job. When Windows will not have it, the processes run without the fence, which is said
    /// once in the log and is still better than reading in the program: a file can then take memory, but not the program.
    /// </summary>
    private void Fence(Process process)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);
            try
            {
                if (!_triedJob)
                {
                    _triedJob = true;
                    _job = new ProcessJob(ProcessMemory, JobMemory, MostProcesses);
                }

                _job?.Add(process);
            }
            catch (Win32Exception e)
            {
                if (!_saidNoFence)
                {
                    _saidNoFence = true;
                    Log("En læseproces kører uden grænse for hukommelse.", e);
                }
            }
        }
    }

    private void Return(Worker worker)
    {
        worker.Reads++;
        worker.LastUsed = Stopwatch.GetTimestamp();
        if (_isDisposed || worker.Reads >= ReadsBeforeRenewal || !worker.IsAlive)
        {
            worker.Dispose();
            return;
        }

        _idle.Add(worker);
        if (_isDisposed && _idle.TryTake(out var late))
        {
            late.Dispose();
        }
    }

    private void CloseIdle()
    {
        var keep = new List<Worker>();
        while (_idle.TryTake(out var worker))
        {
            if (Stopwatch.GetElapsedTime(worker.LastUsed) < IdleTime && worker.IsAlive && !_isDisposed)
            {
                keep.Add(worker);
            }
            else
            {
                worker.Dispose();
            }
        }

        keep.ForEach(_idle.Add);
    }

    private sealed class Worker(Process process) : IDisposable
    {
        private int _isStopped;

        public Stream Input { get; } = process.StandardInput.BaseStream;

        public Stream Output { get; } = process.StandardOutput.BaseStream;

        public int Reads { get; set; }

        public long LastUsed { get; set; } = Stopwatch.GetTimestamp();

        public bool IsAlive
        {
            get
            {
                try
                {
                    return Volatile.Read(ref _isStopped) == 0 && !process.HasExited;
                }
                catch (Exception e) when (e is InvalidOperationException or Win32Exception)
                {
                    return false;
                }
            }
        }

        public static void Stop(Process process)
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

        public void Kill()
        {
            if (Interlocked.Exchange(ref _isStopped, 1) == 0)
            {
                Stop(process);
            }
        }

        public void Dispose()
        {
            Kill();
            process.Dispose();
        }
    }
}
