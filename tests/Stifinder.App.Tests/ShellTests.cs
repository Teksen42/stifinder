using Stifinder.App.Files;
using Stifinder.App.Shell;
using Stifinder.Core;
using Stifinder.Core.Model;

namespace Stifinder.App.Tests;

public sealed class ShellTests
{
    [Theory]
    [InlineData("", StartMode.Window, null)]
    [InlineData(@"C:\Kode", StartMode.Window, @"C:\Kode")]
    [InlineData("C:\"", StartMode.Window, @"C:\")]
    [InlineData("--baggrund", StartMode.Background, null)]
    [InlineData(@"--vis|C:\Kode\a.txt", StartMode.ShowItem, @"C:\Kode\a.txt")]
    [InlineData(@"--ryd-op|C:\Kode", StartMode.Tidy, @"C:\Kode")]
    [InlineData("--vis", StartMode.Window, null)]
    [InlineData("--ukendt", StartMode.Window, null)]
    public void Start_arguments_are_understood(string line, StartMode mode, string? path)
    {
        var arguments = CommandLine.Parse(line.Split('|', StringSplitOptions.RemoveEmptyEntries));

        Assert.Equal((mode, path, false), (arguments.Mode, arguments.Path, arguments.Demo));
    }

    [Fact]
    public void The_editor_and_the_demo_can_be_asked_for()
    {
        Assert.Equal(new StartArguments(StartMode.Editor, @"C:\Kode med mellemrum", "vscode"), CommandLine.Parse(["--editor", "vscode", @"C:\Kode med mellemrum"]));
        Assert.Equal(new StartArguments(StartMode.Window, Demo: true), CommandLine.Parse(["--demo"]));
        Assert.Equal(new StartArguments(StartMode.Background, Demo: true), CommandLine.Parse(["--demo", "--baggrund"]));
    }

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
