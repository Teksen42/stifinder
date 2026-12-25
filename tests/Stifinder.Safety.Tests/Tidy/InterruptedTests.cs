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
