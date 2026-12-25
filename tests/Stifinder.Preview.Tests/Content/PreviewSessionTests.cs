using System.Collections.Concurrent;
using Stifinder.Core.Model;
using Stifinder.Preview.Content;
using Stifinder.Preview.Files;

namespace Stifinder.Preview.Tests.Content;

public sealed class PreviewSessionTests
{
    private static readonly PreviewSessionTiming Fast = new(TimeSpan.FromMilliseconds(40), TimeSpan.FromMilliseconds(60), TimeSpan.FromMilliseconds(600));

    /// <summary>
    /// For the tests that say exactly what is seen. What is quick has a second to be quick in, so a busy computer does not
    /// add a "waiting" of its own, and what is slow never ends by itself.
    /// </summary>
    private static readonly PreviewSessionTiming Roomy = new(TimeSpan.FromMilliseconds(40), TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(30));

    private static readonly TimeSpan Generous = TimeSpan.FromSeconds(30);

    private readonly Screen _screen = new();
    private readonly ConcurrentQueue<string> _loaded = new();

    private static CancellationToken None => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Holding_down_an_arrow_key_loads_only_the_last_file()
    {
        // A selection that rests is meant to be read, and on a busy computer 40 ms can pass between two keys here.
        var session = Session((item, _) => Task.FromResult(Content(item)), Fast with { Debounce = TimeSpan.FromSeconds(1) });
        Task last = Task.CompletedTask;
        for (var i = 0; i < 30; i++)
        {
            last = session.ShowAsync($@"C:\{i}.txt");
            await Task.Delay(3, TestContext.Current.CancellationToken);
        }

        await last;

        Assert.Equal([@"C:\29.txt"], _loaded);
        Assert.Equal(["vis 29.txt"], _screen.Seen);
    }

    [Fact]
    public async Task A_slow_file_is_cancelled_and_never_shown_after_the_next()
    {
        var wasCancelled = false;
        var session = Session(async (item, token) =>
        {
            if (item.Name == "langsom.txt")
            {
                try
                {
                    await Task.Delay(Timeout.InfiniteTimeSpan, token);
                }
                catch (OperationCanceledException)
                {
                    wasCancelled = true;
                    throw;
                }
            }

            return Content(item);
        }, Roomy);

        var slow = session.ShowAsync(@"C:\langsom.txt");
        await _screen.WaitForAsync("venter langsom.txt");
        await session.ShowAsync(@"C:\hurtig.txt").WaitAsync(Generous, None);
        await slow.WaitAsync(Generous, None);

        Assert.True(wasCancelled);
        Assert.Equal(["venter langsom.txt", "vis hurtig.txt"], _screen.Seen);
    }

    [Fact]
    public async Task Work_that_cannot_be_cancelled_does_not_hold_up_the_next_file()
    {
        using var gate = new ManualResetEventSlim();
        var (isStuck, isDone) = (new TaskCompletionSource(), new TaskCompletionSource());
        var session = Session((item, _) =>
        {
            if (item.Name == "fast.png")
            {
                isStuck.SetResult();
                gate.Wait(CancellationToken.None);
                isDone.SetResult();
            }

            return Task.FromResult(Content(item));
        }, Roomy);

        var stuck = session.ShowAsync(@"C:\fast.png");
        try
        {
            await isStuck.Task.WaitAsync(Generous, None);
            await session.ShowAsync(@"C:\b.txt").WaitAsync(Generous, None); // while the first is still at it
            Assert.False(isDone.Task.IsCompleted);
        }
        finally
        {
            gate.Set();
        }

        await isDone.Task.WaitAsync(Generous, None);
        await stuck.WaitAsync(Generous, None);
        await Task.Delay(100, None); // for an answer that should not come

        Assert.Equal("vis b.txt", _screen.Seen.Last());
        Assert.DoesNotContain("vis fast.png", _screen.Seen);
    }

    [Fact]
    public async Task Too_slow_ends_with_a_message()
    {
        var session = Session(async (item, _) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, CancellationToken.None);
            return Content(item);
        }, Roomy with { Longest = TimeSpan.FromSeconds(3) });

        await session.ShowAsync(@"C:\evig.txt").WaitAsync(Generous, None);

        Assert.Equal(["venter evig.txt", "vis evig.txt"], _screen.Seen);
        Assert.Contains("lang tid", Assert.IsType<IconContent>(_screen.Last).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Anything_that_goes_wrong_ends_with_a_message()
    {
        var session = Session((_, _) => throw new InvalidCastException("noget uventet"));
        await session.ShowAsync(@"C:\a.txt");
        Assert.IsType<IconContent>(_screen.Last);
    }

    [Fact]
    public async Task No_path_is_an_empty_screen_at_once_and_a_missing_file_says_so()
    {
        var session = Session((item, _) => Task.FromResult(Content(item)), Fast with { Debounce = TimeSpan.FromSeconds(1) });
        var first = session.ShowAsync(@"C:\a.txt");
        await session.ShowAsync(null);
        await first;
        Assert.Equal(["tom"], _screen.Seen);

        await session.ShowAsync(@"C:\mangler.txt");
        Assert.Equal(PreviewLoader.MissingMessage, _screen.Seen.Last());
    }

    [Fact]
    public async Task A_drive_that_does_not_answer_is_not_waited_for()
    {
        var session = Session((item, _) => Task.FromResult(Content(item)));

        await session.ShowAsync(@"C:\sover.txt").WaitAsync(Generous, None);
        _files.WakeUp();

        Assert.Equal(["Venter på drevet …", "Drevet svarer ikke."], _screen.Seen);
        Assert.Empty(_loaded);
    }

    private readonly SleepyFiles _files = new();

    private PreviewSession Session(Func<PreviewItem, CancellationToken, Task<PreviewContent>> load, PreviewSessionTiming? timing = null) => new(
        _files,
        (item, token) =>
        {
            _loaded.Enqueue(item.Path);
            return load(item, token);
        },
        _screen,
        timing ?? Fast);

    private static PreviewContent Content(PreviewItem item) => new IconContent(item.Name);

    private sealed class Screen : IPreviewScreen
    {
        public ConcurrentQueue<string> Seen { get; } = new();

        public async Task WaitForAsync(string sight)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (!Seen.Contains(sight) && clock.Elapsed < Generous)
            {
                await Task.Delay(10, None);
            }

            Assert.Contains(sight, Seen);
        }

        public PreviewContent? Last { get; private set; }

        public void ShowNothing() => Seen.Enqueue("tom");

        public void ShowMessage(string message) => Seen.Enqueue(message);

        public void ShowWaiting(PreviewItem item) => Seen.Enqueue("venter " + item.Name);

        public void Show(PreviewItem item, PreviewContent content)
        {
            Last = content;
            Seen.Enqueue("vis " + item.Name);
        }
    }

    private sealed class SleepyFiles : IPreviewFiles
    {
        private readonly TaskCompletionSource _isAwake = new();

        public void WakeUp() => _isAwake.TrySetResult();

        public PreviewItem? Look(string path)
        {
            if (path.Contains("sover", StringComparison.Ordinal))
            {
                _isAwake.Task.Wait(Generous);
            }

            return path.Contains("mangler", StringComparison.Ordinal) ? null : new(path, Path.GetFileName(path), @"C:\", "txt", FileKind.Text, 1, DateTime.Now, DateTime.Now, false);
        }

        public Stream OpenRead(string path) => Stream.Null;
    }
}
