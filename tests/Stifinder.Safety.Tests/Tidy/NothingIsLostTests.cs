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
    public void Every_content_is_still_there_after_a_tidy_up(int seed) =>
        Assert.Equal(runs[seed].Before.Contents, runs[seed].Tidied.Contents);

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Every_content_is_still_there_after_undo(int seed) =>
        Assert.Equal(runs[seed].Before.Contents, runs[seed].Undone.Contents);

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Files_in_subfolders_keep_their_place_and_content(int seed) =>
        Assert.All(
            runs[seed].Before.Root.Where(file => file.Key.Contains('\\', StringComparison.Ordinal)),
            file => Assert.Equal(file.Value, runs[seed].Tidied.Root.GetValueOrDefault(file.Key)));

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Nothing_changes_outside_the_folder(int seed) =>
        Assert.Equal([runs[seed].Before.Outside, runs[seed].Before.Outside], [runs[seed].Tidied.Outside, runs[seed].Undone.Outside]);

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Undo_puts_every_moved_file_back_under_its_old_name(int seed)
    {
        var expected = runs[seed].Before.Root.Where(file => !runs[seed].Recycled.Contains(file.Key)).ToDictionary(StringComparer.Ordinal);

        Assert.Equal(expected, runs[seed].Undone.Root);
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void The_outcome_counts_what_really_happened(int seed) =>
        Assert.Equal((runs[seed].Moves, runs[seed].Recycled.Count), (runs[seed].Outcome.Moved, runs[seed].Outcome.Recycled));

    /// <summary>What there was at one moment.</summary>
    public sealed record State(IReadOnlyList<string> Contents, IReadOnlyDictionary<string, string> Root, IReadOnlyDictionary<string, string> Outside);

    public sealed record Run(State Before, State Tidied, State Undone, IReadOnlySet<string> Recycled, int Moves, TidyOutcome Outcome);

    /// <summary>Each folder is tidied up once for the whole class, several at a time.</summary>
    public sealed class Runs : IAsyncLifetime
    {
        private Dictionary<int, Run> _runs = [];

        public Run this[int seed] => _runs[seed];

        public async ValueTask InitializeAsync()
        {
            var seeds = Seeds.Select(row => row.Data).ToList();
            var all = await Task.WhenAll(seeds.Select(seed => Task.Run(async () =>
            {
                using var scenario = new Scenario();
                return await scenario.RunAsync(seed);
            })));
            _runs = seeds.Zip(all).ToDictionary(run => run.First, run => run.Second);
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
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
            await Service().UndoAsync(outcome.JournalId, Token);
            return new Run(before, tidied, Now(), recycled, moves, outcome);
        }

        private State Now() => new(AllContents(), Tree.Of(Box.Root).ToDictionary(StringComparer.Ordinal), Outside());
    }
}
