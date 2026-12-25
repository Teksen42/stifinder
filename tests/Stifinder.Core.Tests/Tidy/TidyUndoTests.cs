using Stifinder.Core.Model;

namespace Stifinder.Core.Tests.Tidy;

public sealed class TidyUndoTests : IDisposable
{
    private readonly TidyHarness _h = new();

    public void Dispose() => _h.Dispose();

    private TidyItem Move(string name, string folder) => new(Path.Combine(_h.Root, name), TidyAction.Move, folder, "", true);

    [Fact]
    public async Task Everything_goes_back_to_how_it_was()
    {
        _h.Add(@"Billeder\gammel.png");
        _h.AddAll("a.png", "b.png", "c.pdf", "d.pdf", "Novafikt 1.pdf", "Novafikt 2.pdf", "Novafikt 3.pdf");
        var before = _h.Tree();
        var plan = await _h.Plan();
        var outcome = await _h.Execute(plan.Items);
        Assert.NotEqual(before, _h.Tree());

        var undo = await _h.NewService().UndoAsync(outcome.JournalId, TestContext.Current.CancellationToken);

        Assert.Equal(7, undo.Restored);
        Assert.Empty(undo.Failures);
        Assert.Equal(before, _h.Tree());
        Assert.True(_h.Service.History().Single().Undone);
    }

    [Fact]
    public async Task Something_new_at_the_old_place_is_not_overwritten()
    {
        _h.Add("brev.pdf", content: "det gamle");
        var outcome = await _h.Execute([Move("brev.pdf", "Dokumenter")]);
        _h.Add("brev.pdf", content: "et nyt brev");

        var undo = await _h.Undo(outcome.JournalId);

        Assert.Equal(1, undo.Restored);
        Assert.Contains("brev (2).pdf", Assert.Single(undo.Failures).Message, StringComparison.Ordinal);
        Assert.Equal("et nyt brev", await File.ReadAllTextAsync(Path.Combine(_h.Root, "brev.pdf"), TestContext.Current.CancellationToken));
        Assert.Equal("det gamle", await File.ReadAllTextAsync(Path.Combine(_h.Root, "brev (2).pdf"), TestContext.Current.CancellationToken));
        Assert.True(_h.Service.History().Single().Undone);
    }

    [Fact]
    public async Task A_new_folder_with_something_else_in_it_stays()
    {
        _h.Add("brev.pdf");
        var outcome = await _h.Execute([Move("brev.pdf", "Dokumenter")]);
        _h.Add(@"Dokumenter\mit eget.pdf");

        await _h.Undo(outcome.JournalId);

        Assert.Equal([@"Dokumenter\", @"Dokumenter\mit eget.pdf", "brev.pdf"], _h.Tree());
    }

    [Fact]
    public async Task A_folder_the_user_had_stays_even_when_it_is_empty()
    {
        _h.Folder("Dokumenter");
        _h.Add("brev.pdf");
        var outcome = await _h.Execute([Move("brev.pdf", "Dokumenter")]);

        await _h.Undo(outcome.JournalId);

        Assert.Equal([@"Dokumenter\", "brev.pdf"], _h.Tree());
    }

    [Fact]
    public async Task Recycled_files_are_said_to_be_in_the_bin()
    {
        _h.AddAll("setup.exe", "brev.pdf");
        var outcome = await _h.Execute([new(Path.Combine(_h.Root, "setup.exe"), TidyAction.Recycle, null, "", true), Move("brev.pdf", "Dokumenter")]);

        var undo = await _h.Undo(outcome.JournalId);

        Assert.Equal(1, undo.Restored);
        Assert.Contains("Papirkurven", Assert.Single(undo.Failures).Message, StringComparison.Ordinal);
        Assert.True(_h.Service.History().Single() is { Undone: true, Recycled: 1, Moved: 1 });
    }

    [Fact]
    public async Task A_partial_undo_can_be_tried_again()
    {
        _h.AddAll("a.pdf", "b.pdf");
        var outcome = await _h.Execute([Move("a.pdf", "Dokumenter"), Move("b.pdf", "Dokumenter")]);

        await using (new FileStream(Path.Combine(_h.Root, @"Dokumenter\b.pdf"), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var first = await _h.Undo(outcome.JournalId);
            Assert.Equal(1, first.Restored);
            Assert.EndsWith("b.pdf", Assert.Single(first.Failures).Path, StringComparison.Ordinal);
            Assert.False(_h.Service.History().Single().Undone);
        }

        var second = await _h.Undo(outcome.JournalId);
        Assert.Equal((1, 0), (second.Restored, second.Failures.Count));
        Assert.Equal(["a.pdf", "b.pdf"], _h.Tree());
        Assert.True(_h.Service.History().Single().Undone);

        var third = await _h.Undo(outcome.JournalId);
        Assert.Equal(0, third.Restored);
        Assert.Single(third.Failures);
    }

    [Fact]
    public async Task A_file_that_is_gone_is_told_and_does_not_block_the_rest()
    {
        _h.AddAll("a.pdf", "b.pdf");
        var outcome = await _h.Execute([Move("a.pdf", "Dokumenter"), Move("b.pdf", "Dokumenter")]);
        File.Delete(Path.Combine(_h.Root, @"Dokumenter\a.pdf"));

        var undo = await _h.Undo(outcome.JournalId);

        Assert.Equal(1, undo.Restored);
        Assert.Single(undo.Failures);
        Assert.True(_h.Service.History().Single().Undone);
    }

    [Fact]
    public async Task When_the_folder_is_away_the_undo_can_wait()
    {
        _h.Add("a.pdf");
        var outcome = await _h.Execute([Move("a.pdf", "Dokumenter")]);
        Directory.Move(_h.Root, _h.Root + "-væk");

        Assert.Equal(0, (await _h.Undo(outcome.JournalId)).Restored);
        Assert.False(_h.Service.History().Single().Undone);

        Directory.Move(_h.Root + "-væk", _h.Root);
        Assert.Equal(1, (await _h.Undo(outcome.JournalId)).Restored);
    }

    /// <summary>The power goes right after the file has moved, before the journal hears about it.</summary>
    [Fact]
    public async Task A_crash_in_the_middle_can_be_undone()
    {
        _h.AddAll("a.pdf", "b.pdf", "c.pdf");
        await _h.Execute([Move("a.pdf", "Dokumenter"), Move("b.pdf", "Dokumenter")]);
        var journal = Assert.Single(Directory.GetFiles(_h.Paths.JournalFolder));
        var lines = (await File.ReadAllLinesAsync(journal, TestContext.Current.CancellationToken)).ToList();
        lines.RemoveAt(lines.Count - 1); // "b is done" never reached the disk,
        await File.WriteAllTextAsync(journal, string.Join('\n', lines) + "\n{\"type\":\"mo", TestContext.Current.CancellationToken); // and the next line was cut.

        var service = _h.NewService();
        var entry = Assert.Single(service.History());
        Assert.Equal(2, entry.Moved);
        var undo = await service.UndoAsync(entry.JournalId, TestContext.Current.CancellationToken);

        Assert.Equal(2, undo.Restored);
        Assert.Equal(["a.pdf", "b.pdf", "c.pdf"], _h.Tree());
        Assert.True(service.History().Single().Undone);
    }

    [Fact]
    public async Task A_move_that_was_planned_but_never_made_is_not_undone()
    {
        _h.AddAll("a.pdf", "b.pdf");
        string? seen = null;
        _h.Files.BeforeMove = (source, _) =>
        {
            if (source.EndsWith("b.pdf", StringComparison.Ordinal))
            {
                // What is on the disk at this very moment is what a power cut would leave.
                using var stream = new FileStream(Directory.GetFiles(_h.Paths.JournalFolder)[0], FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                seen = new StreamReader(stream).ReadToEnd();
            }
        };
        await _h.Execute([Move("a.pdf", "Dokumenter"), Move("b.pdf", "Dokumenter")]);
        Assert.Contains("b.pdf", seen, StringComparison.Ordinal);

        File.Move(Path.Combine(_h.Root, @"Dokumenter\b.pdf"), Path.Combine(_h.Root, "b.pdf"));
        var journal = Directory.GetFiles(_h.Paths.JournalFolder)[0];
        await File.WriteAllTextAsync(journal, seen, TestContext.Current.CancellationToken);
        var service = _h.NewService();

        Assert.Equal(1, service.History().Single().Moved);
        var undo = await service.UndoAsync(service.History().Single().JournalId, TestContext.Current.CancellationToken);

        Assert.Equal((1, 0), (undo.Restored, undo.Failures.Count));
        Assert.Equal(["a.pdf", "b.pdf"], _h.Tree());
    }

    [Fact]
    public async Task History_is_newest_first_and_survives_a_damaged_file()
    {
        _h.AddAll("a.pdf", "b.pdf");
        var first = await _h.Execute([Move("a.pdf", "Dokumenter")]);
        var second = await _h.Execute([Move("b.pdf", "Dokumenter")]);
        await File.WriteAllTextAsync(Path.Combine(_h.Paths.JournalFolder, "20990101-000000-ffffff.jsonl"), "\0\0\0 ødelagt", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(_h.Paths.JournalFolder, "20990101-000001-ffffff.jsonl"), "", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(_h.Paths.JournalFolder, "20990101-000002-ffffff.jsonl"), "null\n[]\n{\"type\":7}\n", TestContext.Current.CancellationToken);

        var history = _h.NewService().History();

        Assert.Equal(2, history.Count);
        Assert.Equal(new[] { first.JournalId, second.JournalId }.Order(StringComparer.Ordinal), history.Select(item => item.JournalId).Order(StringComparer.Ordinal));
        Assert.True(history[0].TimeUtc >= history[1].TimeUtc);
        Assert.Equal(second.JournalId, history[0].JournalId);
    }

    [Fact]
    public void Without_any_tidying_the_history_is_empty() => Assert.Empty(_h.Service.History());

    [Theory]
    [InlineData("")]
    [InlineData("findes-ikke")]
    [InlineData(@"..\indstillinger")]
    public async Task An_unknown_id_is_answered_with_a_message(string id)
    {
        var undo = await _h.Undo(id);

        Assert.Equal(0, undo.Restored);
        Assert.Single(undo.Failures);
    }

    /// <summary>A journal is only a file on the disk. It must not be able to move anything outside its own folder.</summary>
    [Fact]
    public async Task A_journal_cannot_reach_outside_its_folder()
    {
        _h.Add("a.pdf");
        var outcome = await _h.Execute([Move("a.pdf", "Dokumenter")]);
        var journal = Directory.GetFiles(_h.Paths.JournalFolder)[0];
        var outside = _h.Temp.Write(@"udenfor\hemmelig.txt", "x");
        var text = await File.ReadAllTextAsync(journal, TestContext.Current.CancellationToken);
        var escaped = System.Text.Json.JsonEncodedText.Encode(outside).ToString();
        var to = System.Text.Json.JsonEncodedText.Encode(Path.Combine(_h.Root, @"Dokumenter\a.pdf"), System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping).ToString();
        Assert.Contains(to, text, StringComparison.Ordinal);
        await File.WriteAllTextAsync(journal, text.Replace(to, escaped, StringComparison.Ordinal), TestContext.Current.CancellationToken);

        var undo = await _h.NewService().UndoAsync(outcome.JournalId, TestContext.Current.CancellationToken);

        Assert.Equal(0, undo.Restored);
        Assert.True(File.Exists(outside));
    }
}
