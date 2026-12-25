using Stifinder.Core.Model;

namespace Stifinder.Core.Tests.Tidy;

public sealed class TidyExecuteTests : IDisposable
{
    private readonly TidyHarness _h = new();

    public void Dispose() => _h.Dispose();

    private TidyItem Move(string name, string folder) => new(Path.Combine(_h.Root, name), TidyAction.Move, folder, "", true);

    private TidyItem Bin(string name) => new(Path.Combine(_h.Root, name), TidyAction.Recycle, null, "", false);

    [Fact]
    public async Task What_was_ticked_is_moved_and_nothing_else()
    {
        _h.AddAll("a.png", "b.png", "c.pdf", "d.pdf", "e.xyz");
        var plan = await _h.Plan();

        var outcome = await _h.Execute(plan.Items.Where(item => !item.SourcePath.EndsWith("d.pdf", StringComparison.Ordinal)));

        Assert.Equal((3, 0), (outcome.Moved, outcome.Recycled));
        Assert.Empty(outcome.Failures);
        Assert.Equal([@"Billeder\", @"Billeder\a.png", @"Billeder\b.png", @"Dokumenter\", @"Dokumenter\c.pdf", "d.pdf", "e.xyz"], _h.Tree());
        var entry = Assert.Single(_h.Service.History());
        Assert.Equal((outcome.JournalId, _h.Root, TidyHarness.Now, 3, 0, false), (entry.JournalId, entry.Root, entry.TimeUtc, entry.Moved, entry.Recycled, entry.Undone));
    }

    [Fact]
    public async Task A_taken_name_gets_a_number_and_nothing_is_overwritten()
    {
        _h.Add(@"Dokumenter\brev.pdf", content: "det gamle");
        _h.Add("brev.pdf", content: "det nye");

        await _h.Execute([Move("brev.pdf", "Dokumenter")]);

        Assert.Equal("det gamle", await File.ReadAllTextAsync(Path.Combine(_h.Root, @"Dokumenter\brev.pdf"), TestContext.Current.CancellationToken));
        Assert.Equal("det nye", await File.ReadAllTextAsync(Path.Combine(_h.Root, @"Dokumenter\brev (2).pdf"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_name_that_is_taken_in_the_last_moment_gets_the_next_number()
    {
        _h.Add("brev.pdf");
        var raced = false;
        _h.Files.BeforeMove = (_, destination) =>
        {
            if (!raced)
            {
                raced = true;
                File.WriteAllText(destination, "nogen kom først");
            }
        };

        var outcome = await _h.Execute([Move("brev.pdf", "Dokumenter")]);

        Assert.Equal(1, outcome.Moved);
        Assert.Contains(@"Dokumenter\brev (2).pdf", _h.Tree());
        Assert.Equal(1, (await _h.Undo(outcome.JournalId)).Restored);
        Assert.Contains("brev.pdf", _h.Tree());
    }

    [Fact]
    public async Task What_changed_since_the_plan_is_left_alone()
    {
        _h.AddAll("a.png", "b.png", "c.png", "d.png", "e.pdf", "f.pdf");
        var plan = await _h.Plan();
        File.Delete(Path.Combine(_h.Root, "a.png"));
        File.Delete(Path.Combine(_h.Root, "b.png"));
        _h.Folder("b.png");
        _h.Add("c.png", daysOld: 0, content: "redigeret i mellemtiden");

        var outcome = await _h.Execute(plan.Items);

        Assert.Equal(3, outcome.Moved);
        Assert.Equal(["a.png", "b.png", "c.png"], outcome.Failures.Select(failure => Path.GetFileName(failure.Path)).Order(StringComparer.Ordinal));
        Assert.All(outcome.Failures, failure => Assert.True(failure.Message.Length > 10));
        Assert.Contains(@"b.png\", _h.Tree());
        Assert.Contains("c.png", _h.Tree());
    }

    [Theory]
    [InlineData(@"..\udenfor")]
    [InlineData("..")]
    [InlineData(@"C:\Windows\Temp\x")]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("a/b")]
    [InlineData("NUL")]
    public async Task A_target_outside_the_folder_is_refused(string? folder)
    {
        _h.Add("a.pdf");

        var outcome = await _h.Execute([new(Path.Combine(_h.Root, "a.pdf"), TidyAction.Move, folder, "", true)]);

        Assert.Equal(0, outcome.Moved);
        Assert.Single(outcome.Failures);
        Assert.Equal(["a.pdf"], _h.Tree());
    }

    [Fact]
    public async Task A_target_that_is_a_link_to_somewhere_else_is_refused()
    {
        var elsewhere = _h.Temp.Combine("et andet sted");
        _h.Junction("Billeder", elsewhere);
        _h.Add("a.png");

        var outcome = await _h.Execute([Move("a.png", "Billeder")]);

        Assert.Single(outcome.Failures);
        Assert.Empty(Directory.GetFiles(elsewhere));
        Assert.True(File.Exists(Path.Combine(_h.Root, "a.png")));
    }

    [Fact]
    public async Task Only_loose_files_in_the_folder_can_be_moved()
    {
        var inside = _h.Add(@"Studie\noter.docx");
        var outside = _h.Temp.Write("udenfor.txt", "x");
        _h.Add("a.pdf");

        var outcome = await _h.Execute(
        [
            new(inside, TidyAction.Move, "Dokumenter", "", true),
            new(outside, TidyAction.Move, "Dokumenter", "", true),
            new(Path.Combine(_h.Root, "Studie"), TidyAction.Move, "Dokumenter", "", true),
            new(Path.Combine(_h.Root, "..", "udenfor.txt"), TidyAction.Recycle, null, "", true),
        ]);

        Assert.Equal(4, outcome.Failures.Count);
        Assert.Equal((0, 0), (outcome.Moved, outcome.Recycled));
        Assert.True(File.Exists(inside) && File.Exists(outside));
        Assert.DoesNotContain(@"Dokumenter\", _h.Tree());
    }

    [Fact]
    public async Task One_failure_does_not_stop_the_rest()
    {
        _h.AddAll("a.pdf", "b.pdf", "c.pdf");
        _h.Files.BeforeMove = (source, _) =>
        {
            if (source.EndsWith("b.pdf", StringComparison.Ordinal))
            {
                throw new UnauthorizedAccessException("Access denied");
            }
        };

        var outcome = await _h.Execute([Move("a.pdf", "Dokumenter"), Move("b.pdf", "Dokumenter"), Move("c.pdf", "Dokumenter")]);

        Assert.Equal(2, outcome.Moved);
        var failure = Assert.Single(outcome.Failures);
        Assert.EndsWith("b.pdf", failure.Path, StringComparison.Ordinal);
        Assert.Contains("lov", failure.Message, StringComparison.Ordinal);
        Assert.Equal(2, _h.Service.History().Single().Moved);
    }

    [Fact]
    public async Task A_file_that_is_open_gets_a_message_that_says_so()
    {
        var path = _h.Add("åben.pdf");
        await using var open = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);

        var outcome = await _h.Execute([Move("åben.pdf", "Dokumenter")]);

        Assert.Contains("åben i et andet program", Assert.Single(outcome.Failures).Message, StringComparison.Ordinal);
        Assert.Equal(["åben.pdf"], _h.Tree()); // The folder that was made for it is gone again.
        Assert.Empty(_h.Service.History());
    }

    [Fact]
    public async Task Recycling_goes_through_the_bin()
    {
        _h.Add("rapport.pdf", content: "ens", daysOld: 40);
        _h.Add("rapport (1).pdf", content: "ens", daysOld: 50);
        _h.AddAll("a.png", "b.png", "c.pdf");
        var plan = await _h.Plan();

        var outcome = await _h.Execute(plan.Items);

        Assert.Equal((4, 1), (outcome.Moved, outcome.Recycled));
        Assert.Equal([Path.Combine(_h.Root, "rapport (1).pdf")], _h.Files.Recycled);
        Assert.Contains(@"Dokumenter\rapport.pdf", _h.Tree());
    }

    [Fact]
    public async Task The_last_copy_is_never_recycled()
    {
        _h.Add("rapport.pdf", content: "ens", daysOld: 40);
        _h.Add("rapport (1).pdf", content: "ens", daysOld: 50);
        _h.AddAll("a.png", "b.png");
        var plan = await _h.Plan();
        File.Delete(Path.Combine(_h.Root, "rapport.pdf"));

        var outcome = await _h.Execute(plan.Items.Where(item => item.Action == TidyAction.Recycle));

        Assert.Equal(0, outcome.Recycled);
        Assert.Single(outcome.Failures);
        Assert.True(File.Exists(Path.Combine(_h.Root, "rapport (1).pdf")));
    }

    [Fact]
    public async Task What_cannot_be_recycled_is_left_alone()
    {
        _h.AddAll("setup.exe", "sky.exe");
        File.SetAttributes(Path.Combine(_h.Root, "sky.exe"), FileAttributes.Offline);
        _h.Files.BeforeRecycle = _ => throw new IOException("Too big for the bin");

        var outcome = await _h.Execute([Bin("setup.exe"), Bin("sky.exe")]);

        Assert.Equal(0, outcome.Recycled);
        Assert.Equal(2, outcome.Failures.Count);
        Assert.Contains("OneDrive", outcome.Failures[1].Message, StringComparison.Ordinal);
        Assert.Equal(["setup.exe", "sky.exe"], _h.Tree());
    }

    [Fact]
    public async Task Progress_counts_the_files()
    {
        _h.AddAll("a.pdf", "b.pdf", "c.pdf");
        var seen = new List<int>();

        await _h.Execute([Move("a.pdf", "Dokumenter"), Move("mangler.pdf", "Dokumenter"), Move("c.pdf", "Dokumenter")], new Direct(seen.Add));

        Assert.Equal([1, 2, 3], seen);
    }

    [Fact]
    public async Task Cancelling_stops_between_files_and_what_was_done_can_be_undone()
    {
        _h.AddAll("a.pdf", "b.pdf", "c.pdf", "d.pdf");
        using var cancel = new CancellationTokenSource();

        var outcome = await _h.Service.ExecuteAsync(
            _h.Root,
            [Move("a.pdf", "Dokumenter"), Move("b.pdf", "Dokumenter"), Move("c.pdf", "Dokumenter"), Move("d.pdf", "Dokumenter")],
            new Direct(done =>
            {
                if (done == 2)
                {
                    cancel.Cancel();
                }
            }),
            cancel.Token);

        Assert.Equal(2, outcome.Moved);
        Assert.Contains("c.pdf", _h.Tree());
        Assert.Equal(2, (await _h.Undo(outcome.JournalId)).Restored);
        Assert.Equal(["a.pdf", "b.pdf", "c.pdf", "d.pdf"], _h.Tree());
    }

    [Fact]
    public async Task A_name_windows_reads_as_another_file_is_not_followed()
    {
        _h.Add("brev", content: "et andet");
        _h.Add("brev.pdf");

        var outcome = await _h.Execute([Move("brev.", "Dokumenter"), Move("brev ", "Dokumenter")]);

        Assert.Equal(2, outcome.Failures.Count);
        Assert.Equal(["brev", "brev.pdf"], _h.Tree());
    }

    [Fact]
    public async Task Without_a_journal_nothing_is_moved()
    {
        _h.Add("a.pdf");
        await File.WriteAllTextAsync(_h.Paths.JournalFolder, "en fil, hvor mappen skulle være", TestContext.Current.CancellationToken);

        var outcome = await _h.Execute([Move("a.pdf", "Dokumenter")]);

        Assert.Equal(0, outcome.Moved);
        Assert.Single(outcome.Failures);
        Assert.Equal(["a.pdf"], _h.Tree());
    }

    private sealed class Direct(Action<int> report) : IProgress<int>
    {
        public void Report(int value) => report(value);
    }
}
