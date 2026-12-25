using Stifinder.App.Files;
using Stifinder.App.Shell;
using Stifinder.Core;
using Stifinder.Core.Model;

namespace Stifinder.App.Tests;

public sealed class ShellTests
{
    [Fact]
    public void Every_hotkey_on_offer_can_be_read()
    {
        Assert.Equal(new HotkeyGesture(8 | 4, 'F'), HotkeyGesture.Parse("Win+Shift+F"));
        Assert.Equal(new HotkeyGesture(2 | 1, 0x20), HotkeyGesture.Parse("ctrl + alt + space"));
        Assert.All(HotkeyGesture.Choices, choice => Assert.NotNull(HotkeyGesture.Parse(choice)));
    }

    [Theory]
    [InlineData("F")]
    [InlineData("Shift+F")]
    [InlineData("Win+Shift")]
    [InlineData("Ctrl+Hest")]
    [InlineData("")]
    public void A_hotkey_that_would_get_in_the_way_is_refused(string gesture) => Assert.Null(HotkeyGesture.Parse(gesture));

    [Fact]
    public async Task A_second_start_hands_its_arguments_to_the_first()
    {
        var name = "Stifinder-test-" + Guid.NewGuid().ToString("N");
        var received = new TaskCompletionSource<IReadOnlyList<string>>();

        // The mutex belongs to the thread that took it, so all of it happens on one thread of its own.
        using var ready = new ManualResetEventSlim();
        using var done = new ManualResetEventSlim();
        var first = new Thread(() =>
        {
            using var instance = SingleInstance.TryBecomeFirst(name)!;
            instance.Received += (_, arguments) => received.TrySetResult(arguments);
            instance.Listen();
            ready.Set();
            done.Wait();
        });
        first.Start();
        ready.Wait(TestContext.Current.CancellationToken);
        try
        {
            Assert.Null(SingleInstance.TryBecomeFirst(name));
            Assert.True(SingleInstance.HandOver(name, ["--vis", @"C:\Æbler og pærer\ø.txt"]));
            Assert.Equal(["--vis", @"C:\Æbler og pærer\ø.txt"], await received.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        }
        finally
        {
            done.Set();
            first.Join();
        }
    }

    [Fact]
    public void The_window_remembers_and_a_broken_file_is_no_problem()
    {
        var root = Directory.CreateTempSubdirectory("stifinder-tilstand-").FullName;
        try
        {
            var paths = new AppPaths(root);
            new UiStateStore(paths).Change(state => state with { Window = new(-1200, 40, 1000, 700, true), Pinned = [@"C:\Kode"], SortColumn = SortColumn.Modified });

            var again = new UiStateStore(paths);
            again.Load();
            Assert.Equal(new WindowPlace(-1200, 40, 1000, 700, true), again.Current.Window);
            Assert.Equal([@"C:\Kode"], again.Current.Pinned);
            Assert.Equal(SortColumn.Modified, again.Current.SortColumn);

            File.WriteAllText(Path.Combine(root, "vindue.json"), "{ halvt");
            var broken = new UiStateStore(paths);
            broken.Load();
            Assert.Null(broken.Current.Window);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
