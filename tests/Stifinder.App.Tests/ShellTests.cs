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
        var listening = false;
        using var ready = new ManualResetEventSlim();
        using var done = new ManualResetEventSlim();
        var first = new Thread(() =>
        {
            using var instance = SingleInstance.TryBecomeFirst(name)!;
            instance.Received += (_, arguments) => received.TrySetResult(arguments);
            instance.Listen();
            listening = Directory.GetFiles(@"\\.\pipe\").Any(pipe => pipe.EndsWith(SingleInstance.PipeName(name), StringComparison.Ordinal)); // only looks: File.Exists would connect
            ready.Set();
            done.Wait();
        });
        first.Start();
        ready.Wait(TestContext.Current.CancellationToken);
        try
        {
            Assert.True(listening); // at once, so a busy computer cannot lose what a second start asks for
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
    public void A_message_that_is_not_a_list_of_texts_is_read_as_no_arguments()
    {
        Assert.Equal(["--vis", "C:\\a"], SingleInstance.Arguments("[\"--vis\",\"C:\\\\a\"]"u8));
        Assert.Empty(SingleInstance.Arguments("[\"--vis\",null]"u8)); // would otherwise fail on the window's own thread
        Assert.Empty(SingleInstance.Arguments("null"u8));
        Assert.Throws<System.Text.Json.JsonException>(() => SingleInstance.Arguments("{\"a\":1}"u8));
        Assert.Throws<System.Text.Json.JsonException>(() => SingleInstance.Arguments(""u8));
    }

    [Fact]
    public void The_log_hides_personal_numbers_in_the_paths_an_error_quotes()
    {
        var line = Log.Line(new DateTime(2026, 12, 25, 10, 0, 0), "Mappe", new FileNotFoundException(@"Could not find file 'C:\Mine filer\Lønseddel 010203-1234.pdf'."));

        Assert.StartsWith("2026-12-25 10:00:00 Mappe: System.IO.FileNotFoundException", line, StringComparison.Ordinal);
        Assert.Contains("Lønseddel [CPR].pdf", line, StringComparison.Ordinal);
        Assert.DoesNotContain("1234", line, StringComparison.Ordinal);
    }

    [Fact]
    public void The_window_remembers_and_a_broken_file_is_no_problem()
    {
        var root = Directory.CreateTempSubdirectory("stifinder-tilstand-").FullName;
        try
        {
            var paths = new AppPaths(root);
            new UiStateStore(paths).Change(state => state with { Window = new(-1200, 40, 1000, 700, true), Pinned = [@"C:\Kode"], SortColumn = SortColumn.Modified, ClosedTidyNotes = ["en"] });

            var again = new UiStateStore(paths);
            again.Load();
            Assert.Equal(new WindowPlace(-1200, 40, 1000, 700, true), again.Current.Window);
            Assert.Equal([@"C:\Kode"], again.Current.Pinned);
            Assert.Equal(SortColumn.Modified, again.Current.SortColumn);
            Assert.Equal(["en"], again.Current.ClosedTidyNotes);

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
