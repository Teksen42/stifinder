using System.Collections.Concurrent;
using Stifinder.Core.Model;
using Stifinder.Preview.Content;
using Stifinder.Preview.Files;

namespace Stifinder.Preview.Tests.Content;

public sealed class PreviewSessionTests
{
    private static readonly PreviewSessionTiming Fast = new(TimeSpan.FromMilliseconds(40), TimeSpan.FromMilliseconds(60), TimeSpan.FromMilliseconds(600));

    private readonly Screen _screen = new();
    private readonly ConcurrentQueue<string> _loaded = new();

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
                    await Task.Delay(5000, token);
                }
                catch (OperationCanceledException)
                {
                    wasCancelled = true;
                    throw;
                }
            }

            return Content(item);
        });

        var slow = session.ShowAsync(@"C:\langsom.txt");
        await Task.Delay(200, TestContext.Current.CancellationToken);
        await session.ShowAsync(@"C:\hurtig.txt");
        await slow;

        Assert.True(wasCancelled);
        Assert.Equal(["venter langsom.txt", "vis hurtig.txt"], _screen.Seen);
    }

    [Fact]
    public async Task Work_that_cannot_be_cancelled_does_not_hold_up_the_next_file()
    {
        using var gate = new ManualResetEventSlim();
        var session = Session((item, _) =>
        {
            if (item.Name == "fast.png")
            {
                gate.Wait(TimeSpan.FromSeconds(10), CancellationToken.None);
            }

            return Task.FromResult(Content(item));
        });

        _ = session.ShowAsync(@"C:\fast.png");
        await Task.Delay(150, TestContext.Current.CancellationToken);
        await session.ShowAsync(@"C:\b.txt").WaitAsync(TimeSpan.FromSeconds(3), TestContext.Current.CancellationToken);
        gate.Set();
        await Task.Delay(100, TestContext.Current.CancellationToken);

        Assert.Equal("vis b.txt", _screen.Seen.Last());
    }

    [Fact]
    public async Task Too_slow_ends_with_a_message()
    {
        var session = Session(async (item, _) =>
        {
            await Task.Delay(3000, CancellationToken.None);
            return Content(item);
        });

        await session.ShowAsync(@"C:\evig.txt").WaitAsync(TimeSpan.FromSeconds(2.5), TestContext.Current.CancellationToken);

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
        var session = Session((item, _) => Task.FromResult(Content(item)));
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

        await session.ShowAsync(@"C:\sover.txt").WaitAsync(TimeSpan.FromSeconds(2.5), TestContext.Current.CancellationToken);

        Assert.Equal(["Venter på drevet …", "Drevet svarer ikke."], _screen.Seen);
        Assert.Empty(_loaded);
    }

    private PreviewSession Session(Func<PreviewItem, CancellationToken, Task<PreviewContent>> load, PreviewSessionTiming? timing = null) => new(
        new FakeFiles(),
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

    private sealed class FakeFiles : IPreviewFiles
    {
        public PreviewItem? Look(string path)
        {
            if (path.Contains("sover", StringComparison.Ordinal))
            {
                Thread.Sleep(3000);
            }

            return path.Contains("mangler", StringComparison.Ordinal) ? null : new(path, Path.GetFileName(path), @"C:\", "txt", FileKind.Text, 1, DateTime.Now, DateTime.Now, false);
        }

        public Stream OpenRead(string path) => Stream.Null;
    }
}
