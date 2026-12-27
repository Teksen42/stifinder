using System.Buffers;
using System.ComponentModel;
using System.Diagnostics;
using Stifinder.Core.Indexing;

namespace Stifinder.Core.Drawing;

/// <param name="Longest">What one page or one picture may take before its process is stopped.</param>
/// <param name="AfterCancel">What it may take once nobody wants it any more. A page that is nearly done is quicker to
/// let finish than a new process is to start.</param>
/// <param name="Idle">How long the process stays when nothing is shown.</param>
/// <param name="KeepInMemory">The largest file, in bytes, the process keeps in memory between two pages.</param>
public sealed record DrawingLimits(TimeSpan Longest, TimeSpan AfterCancel, TimeSpan Idle, long KeepInMemory)
{
    /// <summary>The most pixels that are ever sent back: 96 MB of them, and several times what is on a large screen.</summary>
    public const int MostPixels = 24_000_000;

    public static DrawingLimits Usual { get; } = new(TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(500), TimeSpan.FromSeconds(30), 64L * 1024 * 1024);
}

/// <summary>Why there is nothing to show.</summary>
public enum DrawingProblem
{
    /// <summary>The file is broken, or it stopped the process that read it.</summary>
    Broken,
    TookTooLong,
    Password,
    Empty,
    CloudOnly,

    /// <summary>Gone, or locked by another program.</summary>
    Passing,

    /// <summary>Windows would not start the process.</summary>
    NoProcess,

    /// <summary>A picture of a kind Windows has no codec for.</summary>
    Unknown,

    /// <summary>A picture that would take minutes to read.</summary>
    TooLarge,
}

public sealed class DrawingException(DrawingProblem problem) : Exception(problem.ToString())
{
    public DrawingProblem Problem { get; } = problem;
}

/// <param name="HeightPerWidth">For the first pages. The rest are like the first.</param>
public sealed record PdfOutline(int Pages, IReadOnlyList<double> HeightPerWidth);

/// <param name="Pixels">Rows from the top, four bytes each: blue, green, red and how solid, with the colours already
/// multiplied by that. They are only there until the one who asked returns, and there can be more than belong to the picture.</param>
/// <param name="FullWidth">Of the whole picture in the file, as it is seen.</param>
/// <param name="Pages">More than one for a scanned TIFF file.</param>
public sealed record DrawnPicture(int Width, int Height, byte[] Pixels, bool IsTransparent, int FullWidth, int FullHeight, int Pages);

/// <param name="Still">A frame from the video or the cover of the album.</param>
public sealed record DrawnMedia(TimeSpan? Duration, int Width, int Height, string? Title, string? Artist, DrawnPicture? Still);

/// <summary>
/// Has files drawn for the window in a process of its own (see <see cref="ReadingWorker"/>).
/// <para>
/// Windows' own PDF reader can be kept busy without end by a file of 700 bytes, and a thread that is stuck in it cannot
/// be stopped. A process can. There is one, it takes one job at a time, and it stays between two pages, so the next one
/// comes quickly. Nothing is ever drawn in the program itself instead: a page that cannot be drawn is not shown.
/// </para>
/// </summary>
public sealed class DrawingHost : IDisposable
{
    private const long ProcessMemory = 1024L * 1024 * 1024;
    private const int MostProcesses = 4;
    private const int JobsBeforeRenewal = 2000;
    private const int Attempts = 2;

    /// <summary>
    /// The window sets a place aside for every page, so the number is memory in the window itself. Windows counts about a
    /// million pages in the time a file gets, so a number above this was not counted in a file.
    /// </summary>
    internal const int MostPages = 5_000_000;

    private readonly string? _program;
    private readonly DrawingLimits _limits;
    private readonly SemaphoreSlim _turn = new(1, 1);
    private readonly Lock _gate = new();
    private readonly Timer _idle;
    private ReadingProcess? _process;
    private ProcessJob? _job;
    private bool _isBusy;
    private bool _isShowing;
    private bool _isDisposed;
    private int _closings;

    /// <param name="program">The program that becomes a reading process, as <see cref="ReadingWorker.ProgramForThisProcess"/> finds it.</param>
    public DrawingHost(string? program, DrawingLimits limits)
    {
        ArgumentNullException.ThrowIfNull(limits);
        _program = program;
        _limits = limits;
        _idle = new Timer(_ => CloseWhenIdle());
    }

    /// <summary>
    /// True while something is on screen that the process will be asked about again, such as the pages of a PDF.
    /// The process is then not closed, however long the user reads.
    /// </summary>
    public bool IsShowing
    {
        get => _isShowing;
        set
        {
            lock (_gate)
            {
                _isShowing = value;
                WaitForIdle();
            }
        }
    }

    /// <summary>How many processes there have been, for tests.</summary>
    internal int Starts { get; private set; }

    internal int? ProcessId
    {
        get
        {
            lock (_gate)
            {
                return _process?.Id;
            }
        }
    }

    /// <exception cref="DrawingException">There are no pages to show.</exception>
    public Task<PdfOutline> OpenPdfAsync(string path, CancellationToken cancellationToken) => AskAsync(
        new DrawingRequest(DrawingKind.PdfOpen, path) { Width = 1, Height = 1, KeepInMemory = _limits.KeepInMemory },
        Outline,
        cancellationToken);

    /// <summary>What the process said about a PDF, held to what a file can be.</summary>
    internal static PdfOutline Outline(DrawingReply reply)
    {
        var pages = reply.Numbers is [>= 1 and <= MostPages and var count, ..] ? (int)count : throw new DrawingException(DrawingProblem.Broken);
        var heights = reply.Numbers.Skip(1).Select(height => double.IsFinite(height) ? Math.Clamp(height, 0.05, 20) : 1.414).ToArray();
        return heights.Length > 0 ? new PdfOutline(pages, heights) : throw new DrawingException(DrawingProblem.Broken);
    }

    /// <param name="use">Gets the width, the height and the pixels, four bytes each from the top. They are only there until it returns.</param>
    /// <exception cref="DrawingException">The page cannot be drawn.</exception>
    public Task<T> DrawPageAsync<T>(string path, int page, int pixelWidth, Func<int, int, byte[], T> use, CancellationToken cancellationToken)
    {
        var width = Math.Clamp(pixelWidth, 1, 8192);
        return AskAsync(
            new DrawingRequest(DrawingKind.PdfPage, path) { Page = page, Width = width, Height = DrawingLimits.MostPixels / width, KeepInMemory = _limits.KeepInMemory },
            reply => reply.Picture is { } picture ? use(picture.Width, picture.Height, picture.Pixels) : throw new DrawingException(DrawingProblem.Broken),
            cancellationToken);
    }

    /// <param name="pixelWidth">The room for the picture. A smaller one is not made larger.</param>
    /// <exception cref="DrawingException">The picture cannot be shown.</exception>
    public Task<T> DrawPictureAsync<T>(string path, int pixelWidth, int pixelHeight, Func<DrawnPicture, T> use, CancellationToken cancellationToken) => AskAsync(
        Within(new DrawingRequest(DrawingKind.Picture, path), pixelWidth, pixelHeight),
        reply => reply is { Picture: { } picture, Numbers: [var width, var height, var pages] }
            ? use(new DrawnPicture(picture.Width, picture.Height, picture.Pixels, picture.IsTransparent, Whole(width), Whole(height), Whole(pages)))
            : throw new DrawingException(DrawingProblem.Broken),
        cancellationToken);

    /// <summary>Length, size and a still picture. Nothing is played.</summary>
    /// <exception cref="DrawingException">Windows never answered.</exception>
    public Task<T> ReadMediaAsync<T>(string path, bool isVideo, Func<DrawnMedia, T> use, CancellationToken cancellationToken) => AskAsync(
        Within(new DrawingRequest(isVideo ? DrawingKind.Video : DrawingKind.Sound, path), MediaDrawing.StillSide, MediaDrawing.StillSide),
        reply =>
        {
            if (reply is not { Numbers: [var seconds, var width, var height], Texts: [var title, var artist] })
            {
                throw new DrawingException(DrawingProblem.Broken);
            }

            var still = reply.Picture is { } p ? new DrawnPicture(p.Width, p.Height, p.Pixels, p.IsTransparent, p.Width, p.Height, 1) : null;
            return use(new DrawnMedia(
                seconds is > 0 and < 1e9 ? TimeSpan.FromSeconds(seconds) : null,
                Math.Max(0, Whole(width)),
                Math.Max(0, Whole(height)),
                title.Length > 0 ? title : null,
                artist.Length > 0 ? artist : null,
                still));
        },
        cancellationToken);

    /// <summary>Stops the process now, also in the middle of a page. It is started again when there is something to draw.</summary>
    public void Close()
    {
        lock (_gate)
        {
            _closings++;
            Drop();
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _isDisposed = true;
            _closings++;
            Drop();
            _idle.Dispose();
        }
    }

    private async Task<T> AskAsync<T>(DrawingRequest request, Func<DrawingReply, T> use, CancellationToken cancellationToken)
    {
        // The process works in another folder, where a path from here would mean another file.
        request = request with { Path = Path.GetFullPath(request.Path) };
        var closings = Volatile.Read(ref _closings);
        await _turn.WaitAsync(cancellationToken).ConfigureAwait(false);

        // On a thread of its own, as it only waits. The shared ones have to be free for the alarm that stops the process.
        var work = Task.Factory.StartNew(
            () =>
            {
                try
                {
                    return Ask(request, use, closings, cancellationToken);
                }
                finally
                {
                    _turn.Release();
                }
            },
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default);

        // The one who asked is let go at once. What becomes of the work is then between us and the process.
        _ = work.ContinueWith(static done => _ = done.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
        return await work.WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    private T Ask<T>(DrawingRequest request, Func<DrawingReply, T> use, int closings, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var process = Take(closings);
            byte[]? rented = null;
            try
            {
                if (Answer(process, request, closings, isLast: attempt == Attempts, length => rented = ArrayPool<byte>.Shared.Rent(length), cancellationToken) is not { } reply)
                {
                    continue;
                }

                cancellationToken.ThrowIfCancellationRequested();
                return reply.Status == DrawingStatus.Done ? use(reply) : throw new DrawingException(ProblemOf(reply.Status));
            }
            finally
            {
                if (rented is not null)
                {
                    ArrayPool<byte>.Shared.Return(rented);
                }

                lock (_gate)
                {
                    _isBusy = false;
                    WaitForIdle();
                }
            }
        }
    }

    /// <summary>
    /// Null when the process stopped in the middle by itself. It can also have been closed from outside, so the file gets
    /// one more go in a new one before it is written off.
    /// </summary>
    private DrawingReply? Answer(ReadingProcess process, DrawingRequest request, int closings, bool isLast, Func<int, byte[]> rent, CancellationToken cancellationToken)
    {
        using var limit = new CancellationTokenSource(_limits.Longest);
        var clock = Stopwatch.StartNew();
        try
        {
            using var stop = limit.Token.Register(() => Stop(process));
            using var hurry = cancellationToken.Register(() => limit.CancelAfter(_limits.AfterCancel));
            DrawingProtocol.Write(process.Input, request);
            var reply = DrawingProtocol.ReadReply(process.Output, request, rent);
            process.Reads++;

            // The alarm above rings on the threads that everybody shares, and is late when they are all busy. What counts
            // as too long must not depend on that.
            return clock.Elapsed <= _limits.Longest ? reply : throw new DrawingException(DrawingProblem.TookTooLong);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or ObjectDisposedException or InvalidOperationException)
        {
            // It stopped, by itself or because we stopped it, or it answered something that is not an answer.
            Stop(process);
            cancellationToken.ThrowIfCancellationRequested();
            ThrowIfClosed(closings);
            return WhyItStopped(limit.IsCancellationRequested, clock.Elapsed, _limits.Longest, isLast) is { } problem ? throw new DrawingException(problem) : null;
        }
    }

    /// <summary>Null when it stopped by itself and is worth one more go.</summary>
    internal static DrawingProblem? WhyItStopped(bool alarmed, TimeSpan took, TimeSpan longest, bool isLast) =>
        alarmed || took > longest ? DrawingProblem.TookTooLong : isLast ? DrawingProblem.Broken : null;

    private static int Whole(double number) => number is >= 0 and <= int.MaxValue ? (int)number : 0;

    /// <summary>The room that is asked for, made smaller in both directions when it is more than fits in an answer.</summary>
    private static DrawingRequest Within(DrawingRequest request, int width, int height)
    {
        (width, height) = (Math.Clamp(width, 16, 65_535), Math.Clamp(height, 16, 65_535));
        var scale = Math.Min(1, Math.Sqrt(DrawingLimits.MostPixels / ((double)width * height)));
        return request with { Width = Math.Max(1, (int)(width * scale)), Height = Math.Max(1, (int)(height * scale)) };
    }

    private static DrawingProblem ProblemOf(DrawingStatus status) => status switch
    {
        DrawingStatus.CloudOnly => DrawingProblem.CloudOnly,
        DrawingStatus.Passing => DrawingProblem.Passing,
        DrawingStatus.Password => DrawingProblem.Password,
        DrawingStatus.Empty => DrawingProblem.Empty,
        DrawingStatus.Unknown => DrawingProblem.Unknown,
        DrawingStatus.TooLarge => DrawingProblem.TooLarge,
        _ => DrawingProblem.Broken,
    };

    /// <summary>
    /// Only one at a time comes here. The process is started outside the lock: the window's thread takes the lock too, and
    /// starting can take a while the first time, when the program is looked through for viruses.
    /// </summary>
    private ReadingProcess Take(int closings)
    {
        lock (_gate)
        {
            ThrowIfClosed(closings);
            if (_process is { IsAlive: true, Reads: < JobsBeforeRenewal } ready)
            {
                _isBusy = true;
                return ready;
            }

            Drop();
        }

        // Windows closes the job with the program, and holds it to a limit of memory. Unlike the index, which has to read
        // the file somewhere, the window can do without, so there is no going on without the fence.
        ProcessJob? job = null;
        ReadingProcess process;
        try
        {
            job = new ProcessJob(ProcessMemory, ProcessMemory, MostProcesses);
            process = ReadingProcess.Start(_program ?? throw new InvalidOperationException("No program."), ProcessPriorityClass.Normal, job.Add);
        }
        catch (Exception e) when (e is Win32Exception or IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            job?.Dispose();
            throw new DrawingException(DrawingProblem.NoProcess);
        }

        lock (_gate)
        {
            (_process, _job) = (process, job);
            Starts++;
            if (_isDisposed || _closings != closings)
            {
                Drop();
            }

            ThrowIfClosed(closings);
            _isBusy = true;
            return process;
        }
    }

    private void Stop(ReadingProcess process)
    {
        lock (_gate)
        {
            if (ReferenceEquals(process, _process))
            {
                Drop();
            }
        }
    }

    /// <summary>Closing the job is what stops the process, and it takes no time, so it can be done from the window's thread.</summary>
    private void Drop()
    {
        var (process, job) = (_process, _job);
        (_process, _job) = (null, null);
        job?.Dispose();
        process?.LetGo();
    }

    private void ThrowIfClosed(int closings)
    {
        lock (_gate)
        {
            if (_isDisposed || _closings != closings)
            {
                throw new OperationCanceledException("Closed.");
            }
        }
    }

    private void WaitForIdle()
    {
        if (!_isDisposed)
        {
            _idle.Change(_isShowing || _isBusy || _process is null ? Timeout.InfiniteTimeSpan : _limits.Idle, Timeout.InfiniteTimeSpan);
        }
    }

    private void CloseWhenIdle()
    {
        lock (_gate)
        {
            if (!_isShowing && !_isBusy)
            {
                Drop();
            }
        }
    }
}
