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
        Assert.Contains("papirkurven", Assert.Single(undo.Failures).Message, StringComparison.Ordinal);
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
        var lost = Path.Combine(_h.Root, @"Dokumenter\a.pdf");
        var elsewhere = _h.Temp.Combine("a.pdf");
        File.Move(lost, elsewhere);

        var undo = await _h.Undo(outcome.JournalId);

        Assert.Equal(1, undo.Restored);
        var missing = Assert.Single(undo.Failures);
        Assert.Equal(lost, missing.Path);
        Assert.Contains("Dokumenter", missing.Message, StringComparison.Ordinal);
        Assert.Equal(["b.pdf"], _h.Tree()); // The folder the tidy-up made does not stay behind empty.
        Assert.False(_h.Service.History().Single().Undone);

        File.Move(elsewhere, Path.Combine(_h.Root, "a.pdf")); // Put back by hand, where it belongs.
        var again = await _h.Undo(outcome.JournalId);
        Assert.Equal((1, 0), (again.Restored, again.Failures.Count));
        Assert.True(_h.Service.History().Single().Undone);
    }

    [Fact]
    public async Task Folders_that_got_another_name_can_get_the_old_one_back_and_be_undone()
    {
        _h.AddAll("a.png", "b.png", "c.pdf", "d.pdf");
        var before = _h.Tree();
        var outcome = await _h.Execute((await _h.Plan()).Items);
        var folders = Directory.GetDirectories(_h.Root);
        Assert.Equal(2, folders.Length);
        Array.ForEach(folders, folder => Directory.Move(folder, folder + " 2026"));
        _h.Add("a.png", content: "et andet billede med samme navn");

        var first = await _h.Undo(outcome.JournalId);
        Assert.Equal((0, 4), (first.Restored, first.Failures.Count));
        Assert.All(first.Failures, failure => Assert.Contains("navn", failure.Message, StringComparison.Ordinal));
        Assert.False(_h.Service.History().Single().Undone);

        File.Delete(Path.Combine(_h.Root, "a.png"));
        Array.ForEach(folders, folder => Directory.Move(folder + " 2026", folder));
        var second = await _h.Undo(outcome.JournalId);
        Assert.Equal((4, 0), (second.Restored, second.Failures.Count));
        Assert.Equal(before, _h.Tree());
        Assert.True(_h.Service.History().Single().Undone);
    }

    [Fact]
    public async Task Two_tidy_ups_undone_in_the_wrong_order_can_still_both_be_undone()
    {
        _h.AddAll("novafikt 1.docx", "novafikt 2.docx", "novafikt 3.docx", "hund.jpg", "kat.jpg");
        var before = _h.Tree();
        var one = await _h.Execute((await _h.Plan()).Items);
        var inner = Path.Combine(_h.Root, "Novafikt");
        var two = await _h.Service.ExecuteAsync(
            inner, [.. Directory.GetFiles(inner).Select(file => new TidyItem(file, TidyAction.Move, "Under", "", true))], null, TestContext.Current.CancellationToken);
        Assert.Equal((5, 3), (one.Moved, two.Moved));

        Assert.Equal((2, 3), await Counts(one));
        Assert.Equal((3, 0), await Counts(two));
        Assert.Equal((3, 0), await Counts(one));
        Assert.Equal(before, _h.Tree());
        Assert.All(_h.Service.History(), item => Assert.True(item.Undone));

        async Task<(int, int)> Counts(TidyOutcome outcome) => await _h.Undo(outcome.JournalId) is var undo ? (undo.Restored, undo.Failures.Count) : default;
    }

    /// <summary>Two clicks, or the window and a key at the same time.</summary>
    [Fact]
    public async Task Two_undos_at_once_take_turns()
    {
        var names = Enumerable.Range(1, 12).Select(number => $"{number}.pdf").ToArray();
        _h.AddAll(names);
        var before = _h.Tree();
        var outcome = await _h.Execute(names.Select(name => Move(name, "Dokumenter")));
        var (inside, most) = (0, 0);
        _h.Files.BeforeMove = (_, _) =>
        {
            var now = Interlocked.Increment(ref inside);
            most = Math.Max(most, now);
            Thread.Sleep(20); // Long enough for the other one to get here, if it may.
            Interlocked.Decrement(ref inside);
        };

        var undos = await Task.WhenAll(_h.Undo(outcome.JournalId), _h.Undo(outcome.JournalId));

        Assert.Equal(1, most);
        Assert.Equal([0, 12], undos.Select(undo => undo.Restored).Order());
        Assert.Contains("allerede fortrudt", undos.Single(undo => undo.Restored == 0).Failures.Single().Message, StringComparison.Ordinal);
        Assert.Equal(before, _h.Tree());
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

    /// <summary>
    /// The power goes right after the last file has moved, and the user works on before the undo. The journal only knows
    /// that the file was about to move, so the undo has to put it back or say that it is unsure.
    /// </summary>
    [Theory]
    [InlineData("nothing", 2, 0)]
    [InlineData("edited", 2, 0)] // The same file: it was made at the same moment.
    [InlineData("a new one at the old place", 2, 1)] // Told, because it comes back as "b (2).pdf".
    [InlineData("another file in the new place", 1, 1)]
    [InlineData("gone", 1, 1)]
    [InlineData("gone, and a new one at the old place", 1, 1)]
    public async Task What_the_journal_did_not_hear_is_put_back_or_told(string since, int restored, int told)
    {
        _h.AddAll("a.pdf", "b.pdf");
        var outcome = await _h.Execute([Move("a.pdf", "Dokumenter"), Move("b.pdf", "Dokumenter")]);
        await ForgetTheLastLine(outcome);
        var (old, moved) = (Path.Combine(_h.Root, "b.pdf"), Path.Combine(_h.Root, @"Dokumenter\b.pdf"));
        if (since == "edited")
        {
            await File.AppendAllTextAsync(moved, "og en linje mere", TestContext.Current.CancellationToken);
        }

        if (since.StartsWith("gone", StringComparison.Ordinal) || since.StartsWith("another", StringComparison.Ordinal))
        {
            File.Move(moved, _h.Temp.Combine("gemt.pdf"));
        }

        if (since.StartsWith("another", StringComparison.Ordinal))
        {
            MakeAnother(moved);
        }

        if (since.EndsWith("a new one at the old place", StringComparison.Ordinal))
        {
            MakeAnother(old);
        }

        var service = _h.NewService();
        Assert.Equal(2, service.History().Single().Moved);
        var undo = await service.UndoAsync(outcome.JournalId, TestContext.Current.CancellationToken);

        Assert.Equal((restored, told), (undo.Restored, undo.Failures.Count));
        Assert.Equal(restored == 2, service.History().Single().Undone);
        if (since.StartsWith("another", StringComparison.Ordinal))
        {
            Assert.Equal("noget andet", await File.ReadAllTextAsync(moved, TestContext.Current.CancellationToken)); // Not ours, so not touched.
        }

        static void MakeAnother(string path)
        {
            File.WriteAllText(path, "noget andet");
            File.SetCreationTimeUtc(path, TidyHarness.Now.AddHours(1)); // Windows gives a name that was just used its old time back.
        }
    }

    [Fact]
    public async Task A_file_of_the_same_size_is_not_taken_for_the_one_that_was_moved()
    {
        _h.Add("b.pdf", content: "12345");
        var outcome = await _h.Execute([Move("b.pdf", "Dokumenter")]);
        await ForgetTheLastLine(outcome);
        var moved = Path.Combine(_h.Root, @"Dokumenter\b.pdf");
        File.Delete(moved);
        File.WriteAllText(moved, "abcde");
        File.SetCreationTimeUtc(moved, TidyHarness.Now.AddHours(1));

        var undo = await _h.NewService().UndoAsync(outcome.JournalId, TestContext.Current.CancellationToken);

        Assert.Equal(0, undo.Restored);
        Assert.Contains("usikkert", Assert.Single(undo.Failures).Message, StringComparison.Ordinal);
        Assert.Equal("abcde", File.ReadAllText(moved));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_file_on_its_way_to_the_bin_is_never_forgotten_in_silence(bool newOne)
    {
        var path = _h.Add("setup.exe");
        var outcome = await _h.Execute([new(path, TidyAction.Recycle, null, "", true)]);
        await ForgetTheLastLine(outcome);
        if (newOne)
        {
            File.WriteAllText(path, "hentet igen");
            File.SetCreationTimeUtc(path, TidyHarness.Now.AddHours(1));
        }

        var service = _h.NewService();
        Assert.Equal(1, service.History().Single().Recycled);
        var undo = await service.UndoAsync(outcome.JournalId, TestContext.Current.CancellationToken);

        Assert.Contains("papirkurven", Assert.Single(undo.Failures).Message, StringComparison.Ordinal);
    }

    /// <summary>The power goes during the undo, right after a file came back under another name.</summary>
    [Fact]
    public async Task An_undo_that_stopped_knows_what_it_already_put_back()
    {
        _h.Add("brev.pdf", content: "det gamle");
        var outcome = await _h.Execute([Move("brev.pdf", "Dokumenter")]);
        _h.Add("brev.pdf", content: "et nyt brev");
        await _h.Undo(outcome.JournalId);
        await ForgetTheLastLine(outcome); // "undone",
        await ForgetTheLastLine(outcome); // and "closed".
        var after = _h.Tree();

        var undo = await _h.NewService().UndoAsync(outcome.JournalId, TestContext.Current.CancellationToken);

        Assert.Equal((1, 0), (undo.Restored, undo.Failures.Count));
        Assert.Equal(after, _h.Tree());
        Assert.True(_h.Service.History().Single().Undone);
    }

    /// <summary>A journal from before the times were written down.</summary>
    [Fact]
    public async Task An_old_journal_without_times_can_still_be_undone()
    {
        _h.AddAll("a.pdf", "b.pdf");
        var outcome = await _h.Execute([Move("a.pdf", "Dokumenter"), Move("b.pdf", "Dokumenter")]);
        await ForgetTheLastLine(outcome);
        var journal = Path.Combine(_h.Paths.JournalFolder, outcome.JournalId + ".jsonl");
        var text = await File.ReadAllTextAsync(journal, TestContext.Current.CancellationToken);
        var old = System.Text.RegularExpressions.Regex.Replace(text, @",""(modifiedUtc|createdUtc)"":""[^""]*""", "");
        Assert.NotEqual(text, old);
        await File.WriteAllTextAsync(journal, old, TestContext.Current.CancellationToken);

        Assert.Equal(2, (await _h.NewService().UndoAsync(outcome.JournalId, TestContext.Current.CancellationToken)).Restored);
    }

    private async Task ForgetTheLastLine(TidyOutcome outcome)
    {
        var journal = Path.Combine(_h.Paths.JournalFolder, outcome.JournalId + ".jsonl");
        var lines = await File.ReadAllLinesAsync(journal, TestContext.Current.CancellationToken);
        await File.WriteAllLinesAsync(journal, lines[..^1], TestContext.Current.CancellationToken);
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

    /// <summary>A journal that somebody has written in. What is not a whole path is not a file to look for.</summary>
    [Fact]
    public async Task Lines_without_a_usable_path_stop_neither_the_history_nor_the_undo()
    {
        _h.Add("a.pdf");
        var outcome = await _h.Execute([Move("a.pdf", "Dokumenter")]);
        var journal = Path.Combine(_h.Paths.JournalFolder, outcome.JournalId + ".jsonl");
        var root = System.Text.Json.JsonEncodedText.Encode(_h.Root).ToString();
        await File.AppendAllLinesAsync(
            journal,
            [
                $$"""{"type":"move","number":50,"from":"{{root}}\\b.pdf","to":""}""",
                $$"""{"type":"move","number":51,"from":"","to":"{{root}}\\Dokumenter\\c.pdf"}""",
                $$"""{"type":"move","number":52,"from":"{{root}}\\d\u0000.pdf","to":"{{root}}\\Dokumenter\\d.pdf"}""",
                $$"""{"type":"move","number":53,"from":"e.pdf","to":"Dokumenter\\e.pdf"}""",
                """{"type":"recycle","number":54,"from":""}""",
                """{"type":"done","number":50}""",
            ],
            TestContext.Current.CancellationToken);

        var service = _h.NewService();
        Assert.Equal(1, service.History().Single().Moved);
        var undo = await service.UndoAsync(outcome.JournalId, TestContext.Current.CancellationToken);

        Assert.Equal((1, 0), (undo.Restored, undo.Failures.Count));
        Assert.Equal(["a.pdf"], _h.Tree());
        Assert.True(service.History().Single().Undone);
    }

    /// <summary>
    /// After a power cut the history tells how many files nobody can vouch for, without the user having to press undo
    /// first. They are still counted as moved, since that is the only safe guess.
    /// </summary>
    [Theory]
    [InlineData("nothing", 0)]
    [InlineData("edited", 0)]
    [InlineData("another file in the new place", 1)]
    [InlineData("gone", 1)]
    public async Task The_history_counts_the_files_nobody_knows_about(string since, int uncertain)
    {
        _h.AddAll("a.pdf", "b.pdf");
        var outcome = await _h.Execute([Move("a.pdf", "Dokumenter"), Move("b.pdf", "Dokumenter")]);
        Assert.Equal(0, _h.Service.History().Single().Uncertain);
        await ForgetTheLastLine(outcome);
        var moved = Path.Combine(_h.Root, @"Dokumenter\b.pdf");
        if (since == "edited")
        {
            await File.AppendAllTextAsync(moved, "og en linje mere", TestContext.Current.CancellationToken);
        }
        else if (since != "nothing")
        {
            File.Move(moved, _h.Temp.Combine("gemt.pdf"));
        }

        if (since.StartsWith("another", StringComparison.Ordinal))
        {
            File.WriteAllText(moved, "noget andet");
            File.SetCreationTimeUtc(moved, TidyHarness.Now.AddHours(1));
        }

        var service = _h.NewService();
        var item = service.History().Single();
        Assert.Equal((2, uncertain, false), (item.Moved, item.Uncertain, item.Undone));

        await service.UndoAsync(outcome.JournalId, TestContext.Current.CancellationToken);

        // The undo cannot find out either, so the number stays until the file is back.
        item = service.History().Single();
        Assert.Equal((uncertain, uncertain == 0), (item.Uncertain, item.Undone));
        if (uncertain > 0)
        {
            if (File.Exists(moved))
            {
                File.Delete(moved);
            }

            File.Move(_h.Temp.Combine("gemt.pdf"), Path.Combine(_h.Root, "b.pdf"));
            Assert.Equal(0, service.History().Single().Uncertain);
        }
    }

    /// <summary>A file on its way to the bin that nobody saw arrive is one of them.</summary>
    [Fact]
    public async Task A_file_that_may_be_in_the_bin_is_counted_as_uncertain()
    {
        _h.AddAll("setup.exe", "a.pdf");
        var outcome = await _h.Execute([new(Path.Combine(_h.Root, "setup.exe"), TidyAction.Recycle, null, "", true), Move("a.pdf", "Dokumenter")]);
        var journal = Path.Combine(_h.Paths.JournalFolder, outcome.JournalId + ".jsonl");
        var lines = await File.ReadAllLinesAsync(journal, TestContext.Current.CancellationToken);
        var recycle = Array.FindIndex(lines, line => line.Contains("\"recycle\"", StringComparison.Ordinal));
        await File.WriteAllLinesAsync(journal, lines.Where((_, index) => index != recycle + 1), TestContext.Current.CancellationToken); // Its "done".

        var item = _h.NewService().History().Single();

        Assert.Equal((1, 1, 1), (item.Moved, item.Recycled, item.Uncertain));
    }
}
