using Stifinder.Core.Model;
using Stifinder.Core.Tidy;
using Stifinder.Core.Windows;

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

    /// <summary>Windows can hold what is written back for seconds. At the moment a file moves, its line has to be on the disk itself.</summary>
    [Fact]
    public async Task Every_line_is_on_the_disk_before_its_file_is_touched()
    {
        _h.AddAll("a.pdf", "b.pdf", "setup.exe");
        SeenStream? journal = null;
        using var service = _h.NewService((path, mode, access) => journal = new SeenStream(path, mode, access));
        var safe = new List<bool>();
        void Look(string file) => safe.Add(journal!.OnDisk.Contains(Path.GetFileName(file), StringComparison.Ordinal));
        _h.Files.BeforeMove = (source, _) => Look(source);
        _h.Files.BeforeRecycle = Look;

        await service.ExecuteAsync(_h.Root, [Move("a.pdf", "Dokumenter"), Move("b.pdf", "Dokumenter"), Bin("setup.exe")], null, TestContext.Current.CancellationToken);

        Assert.Equal([true, true, true], safe);
        Assert.Equal(3, journal!.OnDisk.Split("\"done\"").Length - 1); // At the end nothing is left hanging.
    }

    /// <summary>What <see cref="DesktopFiles"/> says itself is shown. What Windows says is only shown when we have words for it.</summary>
    [Theory]
    [InlineData(0, false, "Papirkurven er for fuld.", "for fuld")]
    [InlineData(0, false, @"Could not use C:\Users\navn\setup.exe", "blevet liggende")]
    [InlineData(0, true, "\"setup.exe\": Unspecified error", "blevet liggende")]
    [InlineData(0x80004005, false, "Unspecified error", "blevet liggende")]
    [InlineData(0x80070005, true, "Access is denied", "Windows giver ikke lov til at røre filen")]
    [InlineData(0x80070020, true, "Sharing violation", "åben i et andet program")]
    [InlineData(0x80270020, true, "The destination is a drive", "blevet liggende")] // Not the same 0x20.
    [InlineData(0x80270027, true, "Sharing violation", "åben")]
    [InlineData(0x800700DF, true, "The file size exceeds the limit", "for stor")]
    [InlineData(0x8007FFFF, true, "Something new", "blevet liggende")]
    public async Task The_reason_is_told_in_danish(uint code, bool behind, string message, string expected)
    {
        _h.Add("setup.exe");
        _h.Files.BeforeRecycle = _ => throw Make();
        _h.Files.BeforeMove = (_, _) => throw Make();

        var outcome = await _h.Execute([Bin("setup.exe"), Move("setup.exe", "Programmer")]);

        Assert.Equal(["setup.exe"], _h.Tree());
        Assert.Equal(2, outcome.Failures.Count);
        Assert.All(outcome.Failures, failure => Assert.Contains(expected, failure.Message, StringComparison.Ordinal));

        IOException Make()
        {
            var error = new IOException(message, behind ? new InvalidOperationException() : null);
            error.HResult = code == 0 ? error.HResult : unchecked((int)code);
            return error;
        }
    }

    /// <summary>With the real operations on real files. Nothing here reaches the bin.</summary>
    [Fact]
    public async Task A_file_that_is_open_is_explained_by_the_real_operations_too()
    {
        var path = _h.Add("åben.pdf");
        using var service = new TidyService(_h.Paths, new DesktopFiles(), _h.Assistant, () => _h.Settings, null, _h.Places);
        await using var open = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);

        var outcome = await service.ExecuteAsync(_h.Root, [Move("åben.pdf", "Dokumenter")], null, TestContext.Current.CancellationToken);

        Assert.Contains("åben i et andet program", Assert.Single(outcome.Failures).Message, StringComparison.Ordinal);
        Assert.Equal(["åben.pdf"], _h.Tree());
    }

    [Fact]
    public async Task Long_paths_go_there_and_back_with_the_real_operations()
    {
        using var h = new TidyHarness(new string('m', 120) + "\\" + new string('n', 100));
        h.AddAll([.. Enumerable.Range(0, 6).Select(number => $"{new string((char)('a' + number), 200)}.{(number % 2 == 0 ? "mp3" : "jpg")}")]);
        var before = h.Tree();
        using var service = new TidyService(h.Paths, new DesktopFiles(), h.Assistant, () => h.Settings, new FixedTime(TidyHarness.Now), h.Places);

        var plan = await service.PlanAsync(h.Root, false, TestContext.Current.CancellationToken);
        var outcome = await service.ExecuteAsync(h.Root, plan.Items, null, TestContext.Current.CancellationToken);

        Assert.Equal((6, 0), (outcome.Moved, outcome.Failures.Count));
        Assert.Empty((await service.UndoAsync(outcome.JournalId, TestContext.Current.CancellationToken)).Failures);
        Assert.Equal(before, h.Tree());
    }

    /// <summary>
    /// The window and the command line each have a service of their own. Windows can say yes to both when they move the same
    /// file in the same instant, so it may be counted twice, but every file has to be there and come back.
    /// </summary>
    [Fact]
    public async Task Two_programs_at_once_lose_nothing()
    {
        var names = Enumerable.Range(1, 150).Select(number => $"fil {number}.{(number % 2 == 0 ? "mp3" : "jpg")}").ToArray();
        _h.AddAll(names);
        using var one = _h.NewService();
        using var two = _h.NewService();
        var items = names.Select(name => Move(name, name.EndsWith("mp3", StringComparison.Ordinal) ? "Lyd" : "Billeder")).ToArray();

        var outcomes = await Task.WhenAll(
            one.ExecuteAsync(_h.Root, items, null, TestContext.Current.CancellationToken),
            two.ExecuteAsync(_h.Root, [.. items.Reverse()], null, TestContext.Current.CancellationToken));

        Assert.Empty(Directory.GetFiles(_h.Root));
        Assert.Equal(150, Directory.GetFiles(_h.Root, "*", SearchOption.AllDirectories).Length);
        await Task.WhenAll(
            one.UndoAsync(outcomes[0].JournalId, TestContext.Current.CancellationToken),
            two.UndoAsync(outcomes[1].JournalId, TestContext.Current.CancellationToken));
        Assert.Equal(names.Order(StringComparer.Ordinal), Directory.GetFiles(_h.Root).Select(path => Path.GetFileName(path)).Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_file_another_program_took_first_is_not_counted(bool nameIsTaken)
    {
        _h.Add("a.pdf");
        _h.Files.BeforeMove = (source, destination) =>
        {
            File.Move(source, destination);
            throw nameIsTaken ? new IOException("Findes allerede") { HResult = unchecked((int)0x800700B7) } : new FileNotFoundException();
        };

        var outcome = await _h.Execute([Move("a.pdf", "Dokumenter")]);

        Assert.Equal(0, outcome.Moved);
        Assert.Equal("Filen er der ikke længere.", Assert.Single(outcome.Failures).Message);
        Assert.Empty(_h.Service.History());
    }

    [Fact]
    public async Task A_file_that_is_gone_is_not_said_to_be_where_it_was()
    {
        _h.AddAll("setup.exe", "a.pdf");
        _h.Files.BeforeRecycle = Lose;
        _h.Files.BeforeMove = (source, _) => Lose(source);

        var outcome = await _h.Execute([Bin("setup.exe"), Move("a.pdf", "Dokumenter")]);

        Assert.Equal((0, 0, 2), (outcome.Moved, outcome.Recycled, outcome.Failures.Count));
        Assert.All(outcome.Failures, failure => Assert.DoesNotContain("blevet liggende", failure.Message, StringComparison.Ordinal));
        Assert.Contains("Papirkurven", outcome.Failures[0].Message, StringComparison.Ordinal);
        Assert.Contains("Dokumenter", outcome.Failures[1].Message, StringComparison.Ordinal);

        // The undo does not forget them either.
        Assert.Equal((1, 1), (_h.Service.History().Single().Moved, _h.Service.History().Single().Recycled));
        Assert.Equal(2, (await _h.Undo(outcome.JournalId)).Failures.Count);

        static void Lose(string file)
        {
            File.Delete(file);
            throw new IOException("Windows bekræftede det ikke.");
        }
    }

    [Fact]
    public async Task A_file_that_moved_although_windows_complained_comes_back_with_the_undo()
    {
        _h.Add("a.pdf");
        _h.Files.BeforeMove = (source, destination) =>
        {
            File.Move(source, destination);
            throw new IOException("Windows bekræftede det ikke.");
        };

        var outcome = await _h.Execute([Move("a.pdf", "Dokumenter")]);
        _h.Files.BeforeMove = null;

        Assert.Equal(0, outcome.Moved);
        Assert.Contains("Kig efter den i Dokumenter", Assert.Single(outcome.Failures).Message, StringComparison.Ordinal);
        Assert.Equal(1, _h.Service.History().Single().Moved);
        Assert.Equal(1, (await _h.Undo(outcome.JournalId)).Restored);
        Assert.Equal(["a.pdf"], _h.Tree());
    }

    /// <summary>Windows allows half an emoji in a name, but no text file can hold it, so the journal could not find the file again.</summary>
    [Fact]
    public async Task A_name_with_half_a_character_stays_where_it_is()
    {
        _h.AddAll("a.mp3", "b.mp3", "c.pdf", "d.pdf");
        _h.Add("sang \uD83C.mp3", content: "x");
        var before = _h.Tree();

        var plan = await _h.Plan();
        Assert.Equal(4, plan.Items.Count);
        var outcome = await _h.Execute([Move("sang \uD83C.mp3", "Lyd"), Move("a.mp3", "Lyd \uD83C"), .. plan.Items]);

        Assert.Equal((4, 2), (outcome.Moved, outcome.Failures.Count));
        Assert.Contains("tegn", outcome.Failures[0].Message, StringComparison.Ordinal);
        Assert.Contains("Mappenavnet", outcome.Failures[1].Message, StringComparison.Ordinal);
        Assert.Contains("sang \uD83C.mp3", _h.Tree());
        await _h.Undo(outcome.JournalId);
        Assert.Equal(before, _h.Tree());
    }

    [Fact]
    public async Task A_whole_emoji_in_a_name_is_fine()
    {
        _h.AddAll("sang \U0001F3B5.mp3");
        var outcome = await _h.Execute([Move("sang \U0001F3B5.mp3", "Lyd \U0001F3B5")]);

        Assert.Equal(1, outcome.Moved);
        Assert.Equal(1, (await _h.Undo(outcome.JournalId)).Restored);
        Assert.Equal(["sang \U0001F3B5.mp3"], _h.Tree());
    }

    [Fact]
    public async Task Nor_is_a_folder_with_such_a_name_tidied()
    {
        using var h = new TidyHarness("Rod \uD83C");
        h.AddAll("a.mp3", "b.mp3", "c.pdf", "d.pdf");

        var plan = await h.Plan();

        Assert.Contains("tegn", plan.Refusal, StringComparison.Ordinal);
        Assert.Equal(0, (await h.Execute([new(Path.Combine(h.Root, "a.mp3"), TidyAction.Move, "Lyd", "", true)])).Moved);
    }

    /// <summary>
    /// Explorer, Word and most other programs cannot open a path of 260 characters or more. A file they can open today
    /// must not be moved to where they cannot.
    /// </summary>
    [Fact]
    public async Task A_move_that_would_make_the_path_too_long_for_other_programs_is_not_made()
    {
        var name = new string('a', 255 - _h.Root.Length - 1 - 4) + ".pdf";
        _h.AddAll(name, "kort.pdf");
        Assert.Equal(255, Path.Combine(_h.Root, name).Length);

        var outcome = await _h.Execute([Move(name, "Dokumenter"), Move("kort.pdf", "Dokumenter")]);

        Assert.Equal(1, outcome.Moved);
        Assert.Contains("for langt", Assert.Single(outcome.Failures).Message, StringComparison.Ordinal);
        Assert.Equal([@"Dokumenter\", @"Dokumenter\kort.pdf", name], _h.Tree());
        Assert.Equal(1, _h.Service.History().Single().Moved);
    }

    [Fact]
    public async Task A_folder_made_only_for_a_path_that_got_too_long_is_removed_again()
    {
        var name = new string('a', 255 - _h.Root.Length - 1 - 4) + ".pdf";
        _h.Add(name);

        var outcome = await _h.Execute([Move(name, "Dokumenter")]);

        Assert.Equal(0, outcome.Moved);
        Assert.Equal([name], _h.Tree());
        Assert.Empty(_h.Service.History());
    }

    /// <summary>Knows which part of what was written has been forced to the disk.</summary>
    private sealed class SeenStream(string path, FileMode mode, FileAccess access) : FileStream(path, mode, access, FileShare.Read, bufferSize: 0)
    {
        public string OnDisk { get; private set; } = "";

        public override void Flush(bool flushToDisk)
        {
            base.Flush(flushToDisk);
            if (flushToDisk)
            {
                using var written = new StreamReader(new FileStream(Name, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
                OnDisk = written.ReadToEnd();
            }
        }
    }

    private sealed class Direct(Action<int> report) : IProgress<int>
    {
        public void Report(int value) => report(value);
    }
}
