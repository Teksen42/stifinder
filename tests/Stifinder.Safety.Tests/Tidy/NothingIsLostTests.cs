using Stifinder.Core.Model;
using Stifinder.Fixtures;
using Stifinder.Safety.Tests.Support;

namespace Stifinder.Safety.Tests.Tidy;

/// <summary>Random messy folders, the same every time for the same seed: tidied up, and then undone.</summary>
public sealed class NothingIsLostTests(NothingIsLostTests.Runs runs) : IClassFixture<NothingIsLostTests.Runs>
{
    public static TheoryData<int> Seeds => [.. Enumerable.Range(1, 10)];

    [Theory]
    [MemberData(nameof(Seeds))]
    public async Task Every_content_is_still_there_after_a_tidy_up(int seed)
    {
        var run = await runs.OfAsync(seed);

        Assert.Equal(run.Before.Contents, run.Tidied.Contents);
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public async Task Every_content_is_still_there_after_undo(int seed)
    {
        var run = await runs.OfAsync(seed);

        Assert.Equal(run.Before.Contents, run.Undone.Contents);
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public async Task Files_in_subfolders_keep_their_place_and_content(int seed)
    {
        var run = await runs.OfAsync(seed);

        Assert.All(
            run.Before.Root.Where(file => file.Key.Contains('\\', StringComparison.Ordinal)),
            file => Assert.Equal(file.Value, run.Tidied.Root.GetValueOrDefault(file.Key)));
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public async Task Nothing_changes_outside_the_folder(int seed)
    {
        var run = await runs.OfAsync(seed);

        Assert.Equal([run.Before.Outside, run.Before.Outside], [run.Tidied.Outside, run.Undone.Outside]);
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public async Task Undo_puts_every_moved_file_back_under_its_old_name(int seed)
    {
        var run = await runs.OfAsync(seed);
        var expected = run.Before.Root.Where(file => !run.Recycled.Contains(file.Key)).ToDictionary(StringComparer.Ordinal);

        Assert.Equal(expected, run.Undone.Root);
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public async Task The_outcome_counts_what_really_happened(int seed)
    {
        var run = await runs.OfAsync(seed);

        Assert.Equal((run.Moves, run.Recycled.Count), (run.Outcome.Moved, run.Outcome.Recycled));
    }

    /// <summary>What there was at one moment.</summary>
    public sealed record State(IReadOnlyList<string> Contents, IReadOnlyDictionary<string, string> Root, IReadOnlyDictionary<string, string> Outside);

    public sealed record Run(State Before, State Tidied, State Undone, IReadOnlySet<string> Recycled, int Moves, TidyOutcome Outcome);

    /// <summary>Each folder is tidied up once for the whole class, all at the same time. A run that fails only fails its own seed.</summary>
    public sealed class Runs : IAsyncLifetime
    {
        private Dictionary<int, Task<Run>> _runs = [];

        public Task<Run> OfAsync(int seed) => _runs[seed];

        public ValueTask InitializeAsync()
        {
            _runs = Seeds.Select(row => row.Data).ToDictionary(seed => seed, seed => Task.Run(async () =>
            {
                using var scenario = new Scenario();
                return await scenario.RunAsync(seed);
            }));
            return ValueTask.CompletedTask;
        }

        public async ValueTask DisposeAsync() => await Task.WhenAll(_runs.Values).ContinueWith(_ => { }, TaskScheduler.Default);
    }

    private sealed class Scenario : TidyTest
    {
        public async Task<Run> RunAsync(int seed)
        {
            RandomTree.Fill(Box.Root, seed, 50);
            var before = Now();
            var outcome = await ExecuteAsync(RandomItems(seed));
            var tidied = Now();
            var recycled = Files.Done.Where(change => change.Destination is null).Select(change => Path.GetFileName(change.Source)).ToHashSet(StringComparer.Ordinal);
            var moves = Files.Done.Count - recycled.Count;
            await UndoAsync(outcome);
            return new Run(before, tidied, Now(), recycled, moves, outcome);
        }

        private State Now() => new(AllContents(), Tree.Of(Box.Root).ToDictionary(StringComparer.Ordinal), Outside());
    }
}
