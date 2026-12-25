using Stifinder.Core.Model;
using Stifinder.Safety.Tests.Support;

namespace Stifinder.Safety.Tests.Tidy;

/// <summary>
/// The computer or the program stops in the middle. The tidy-up runs in a process of its own that is killed at a
/// certain move, and a new one then works on what is left in the data folder.
/// </summary>
public sealed class InterruptedTests : TidyTest
{
    private const int Count = 6;

    /// <summary>The first, a middle and the last move, just before and just after the file has moved.</summary>
    public static TheoryData<CrashPoint, int> Moments =>
        new MatrixTheoryData<CrashPoint, int>([CrashPoint.BeforeTheMove, CrashPoint.AfterTheMove], [1, 3, Count]);

    [Theory]
    [MemberData(nameof(Moments))]
    public async Task A_tidy_up_that_was_killed_can_be_undone(CrashPoint point, int move)
    {
        var before = SixFiles();
        await Child.CrashWhileTidyingAsync(Box, Target, point, move);

        var service = Service();
        foreach (var journal in service.History())
        {
            await service.UndoAsync(journal.JournalId, Token);
        }

        Assert.Equal(before, Tree.Of(Box.Root));
    }

    [Theory]
    [InlineData(CrashPoint.AfterTheMove, 1)]
    [InlineData(CrashPoint.AfterTheMove, 3)]
    public async Task A_tidy_up_that_was_killed_is_in_the_history(CrashPoint point, int move)
    {
        SixFiles();
        await Child.CrashWhileTidyingAsync(Box, Target, point, move);

        var journal = Assert.Single(Service().History());
        Assert.Equal((Box.Root, false), (journal.Root, journal.Undone));
    }

    [Theory]
    [InlineData(CrashPoint.BeforeTheMove, 1)]
    [InlineData(CrashPoint.BeforeTheMove, 3)]
    [InlineData(CrashPoint.AfterTheMove, 3)]
    [InlineData(CrashPoint.AfterTheMove, Count)]
    public async Task An_undo_that_was_killed_can_be_finished(CrashPoint point, int move)
    {
        var before = SixFiles();
        var outcome = await ExecuteAsync(AllSix());
        await Child.CrashWhileUndoingAsync(Box, point, move);

        await Service().UndoAsync(outcome.JournalId, Token);

        Assert.Equal(before, Tree.Of(Box.Root));
    }

    /// <summary>
    /// At the next start the history tells how many files nobody can vouch for, before the user has pressed anything. A
    /// file that lies whole in one of the two places is not one of them, whichever line the journal lost.
    /// </summary>
    [Theory]
    [MemberData(nameof(Moments))]
    public async Task A_tidy_up_that_was_killed_has_no_uncertain_files_while_they_can_all_be_seen(CrashPoint point, int move)
    {
        SixFiles();
        await Child.CrashWhileTidyingAsync(Box, Target, point, move);

        foreach (var journal in Service().History())
        {
            Assert.Equal(0, journal.Uncertain);
            Assert.Equal(point == CrashPoint.AfterTheMove ? move : move - 1, journal.Moved);
        }
    }

    /// <summary>The file that was in the middle of its move when the program died is gone from both places.</summary>
    [Theory]
    [InlineData(CrashPoint.BeforeTheMove, 1)]
    [InlineData(CrashPoint.BeforeTheMove, 4)]
    [InlineData(CrashPoint.AfterTheMove, 1)]
    [InlineData(CrashPoint.AfterTheMove, 4)]
    public async Task A_file_that_was_on_its_way_and_cannot_be_found_is_counted_as_uncertain(CrashPoint point, int move)
    {
        SixFiles();
        await Child.CrashWhileTidyingAsync(Box, Target, point, move);
        var away = Path.Combine(Box.Path, "taget.txt");
        var (here, there) = (Box.In($"fil {move}.txt"), Directory.GetFiles(Box.In(Target), $"fil {move}*.txt").Where(file => File.ReadAllText(file) == $"indhold {move}").SingleOrDefault());
        File.Move(point == CrashPoint.AfterTheMove ? there! : here, away);

        var journal = Assert.Single(Service().History());
        Assert.Equal((1, false), (journal.Uncertain, journal.Undone));
        Assert.Equal(move, journal.Moved); // Counted as moved, because that is the safe guess.

        // The undo puts the others back, cannot find this one either, and leaves the tidy-up open.
        await Service().UndoAsync(journal.JournalId, Token);
        journal = Assert.Single(Service().History());
        Assert.Equal((1, false), (journal.Uncertain, journal.Undone));

        // When the file turns up where it came from, nothing is uncertain any more.
        File.Move(away, here);
        if (move == 1)
        {
            Assert.Empty(Service().History()); // It was the only file, and it never moved, so nothing happened at all.
            return;
        }

        Assert.Equal(0, Assert.Single(Service().History()).Uncertain);
        await Service().UndoAsync(journal.JournalId, Token);
        Assert.True(Assert.Single(Service().History()).Undone);
    }

    [Fact]
    public async Task A_tidy_up_after_a_crash_works_as_usual()
    {
        SixFiles();
        await Child.CrashWhileTidyingAsync(Box, Target, CrashPoint.AfterTheMove, 2);

        var outcome = await ExecuteAsync(AllSix());

        Assert.Empty(Directory.GetFiles(Box.Root));
        Assert.Equal(Count - 2, outcome.Moved);
    }

    [Fact]
    public async Task A_tidy_up_the_user_stops_can_be_undone()
    {
        var before = SixFiles();
        using var stop = new CancellationTokenSource();
        Files.After = change =>
        {
            if (change.Number == 3)
            {
                stop.Cancel();
            }
        };

        try
        {
            await Service().ExecuteAsync(Box.Root, AllSix(), cancellationToken: stop.Token);
        }
        catch (OperationCanceledException)
        {
        }

        Files.After = null;
        await Service().UndoAsync(Assert.Single(Service().History()).JournalId, Token);

        Assert.Equal(before, Tree.Of(Box.Root));
    }

    [Fact]
    public async Task A_tidy_up_the_user_stops_does_not_go_on()
    {
        SixFiles();
        using var stop = new CancellationTokenSource();
        Files.After = change =>
        {
            if (change.Number == 3)
            {
                stop.Cancel();
            }
        };

        try
        {
            await Service().ExecuteAsync(Box.Root, AllSix(), cancellationToken: stop.Token);
        }
        catch (OperationCanceledException)
        {
        }

        Assert.Equal(3, Files.Calls);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(40)]
    [InlineData(200)]
    public async Task A_journal_that_lost_its_end_does_no_damage(int lost)
    {
        SixFiles();
        var before = AllContents();
        await ExecuteAsync(AllSix());
        foreach (var file in Directory.GetFiles(Box.Data.JournalFolder, "*", SearchOption.AllDirectories))
        {
            using var stream = new FileStream(file, FileMode.Open);
            stream.SetLength(Math.Max(0, stream.Length - lost));
        }

        var service = Service();
        foreach (var journal in service.History())
        {
            await service.UndoAsync(journal.JournalId, Token);
        }

        Assert.Equal(before, AllContents());
    }

    [Fact]
    public async Task A_ruined_journal_does_not_hide_the_others()
    {
        ThreeFiles();
        var ruined = await ExecuteAsync(Move("a.txt"));
        foreach (var file in Directory.GetFiles(Box.Data.JournalFolder, "*", SearchOption.AllDirectories))
        {
            File.WriteAllBytes(file, [0, 1, 2, 3, 0xFF, 0xFE, (byte)'{', (byte)'"']);
        }

        var good = await ExecuteAsync(Move("b.txt"));

        Assert.Contains(good.JournalId, Service().History().Where(journal => journal.JournalId != ruined.JournalId).Select(journal => journal.JournalId));
    }

    private SortedDictionary<string, string> SixFiles()
    {
        for (var i = 1; i <= Count; i++)
        {
            Box.Write($"fil {i}.txt", $"indhold {i}");
        }

        // One name is taken, so the journal has to remember that the file got another name.
        Box.Write($"{Target}\\fil 3.txt", "var her først");
        return Tree.Of(Box.Root);
    }

    private TidyItem[] AllSix() => [.. Enumerable.Range(1, Count).Select(i => Move($"fil {i}.txt"))];
}
