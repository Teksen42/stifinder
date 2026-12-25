using Stifinder.Core.Model;
using Stifinder.Fixtures;
using Stifinder.Safety.Tests.Subjects;
using Stifinder.Safety.Tests.Support;

namespace Stifinder.Safety.Tests.Tidy;

/// <summary>A messy folder, a tidy-up that works on it, and the questions every test asks afterwards.</summary>
public abstract class TidyTest : IDisposable
{
    /// <summary>A folder name no test has files in from the start.</summary>
    protected const string Target = "Samlet";

    /// <summary>The file <see cref="ExecuteOrRefuseAsync"/> always moves. Made by <see cref="MakeOrdinary"/>.</summary>
    protected const string Ordinary = "almindelig.txt";

    protected const string OrdinaryTarget = "Almindelige";

    private protected TidyTest() => Files = new PretendFiles(Box.Bin);

    protected static CancellationToken Token => TestContext.Current.CancellationToken;

    protected Sandbox Box { get; } = new();

    protected PretendFiles Files { get; }

    public void Dispose()
    {
        Box.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <summary>A new one each time, as after a restart: what it knows comes from the data folder.</summary>
    protected ITidyService Service(IAssistant? assistant = null) =>
        Subject.Current.Tidy(Box.Data, Files, assistant ?? new RecordingAssistant { IsReady = false }, Box.UserProfile);

    protected TidyItem Move(string name, string target = Target) => new(Box.In(name), TidyAction.Move, target, "test", true);

    protected TidyItem Recycle(string name) => new(Box.In(name), TidyAction.Recycle, null, "test", true);

    /// <summary>Carries out a tidy-up that has something to do. One that refuses the folder also loses nothing, so that must never pass.</summary>
    protected async Task<TidyOutcome> ExecuteAsync(params IReadOnlyList<TidyItem> items)
    {
        var outcome = await Service().ExecuteAsync(Box.Root, items, cancellationToken: Token);
        Assert.True(outcome.Moved > 0, $"Intet blev flyttet: {string.Join(", ", outcome.Failures.Take(3).Select(failure => failure.Message))}");
        return outcome;
    }

    /// <summary>Undoes a tidy-up that has something to put back, for the same reason.</summary>
    protected async Task<UndoOutcome> UndoAsync(TidyOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        var undone = await Service().UndoAsync(outcome.JournalId, Token);
        Assert.True(undone.Restored > 0, $"Intet blev lagt tilbage: {string.Join(", ", undone.Failures.Take(3).Select(failure => failure.Message))}");
        return undone;
    }

    /// <summary>
    /// For items that make no sense. Refusing them all with an exception is as good as refusing them one by one. An
    /// ordinary item is always carried out beside them, so a test cannot pass because the whole folder was refused.
    /// </summary>
    protected async Task ExecuteOrRefuseAsync(params IReadOnlyList<TidyItem> items)
    {
        TidyOutcome outcome;
        try
        {
            outcome = await Service().ExecuteAsync(Box.Root, [.. items, Move(Ordinary, OrdinaryTarget)], cancellationToken: Token);
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException)
        {
            outcome = await ExecuteAsync(Move(Ordinary, OrdinaryTarget));
        }

        Assert.True(File.Exists(Box.In($"{OrdinaryTarget}\\{Ordinary}")), $"Den almindelige fil blev ikke flyttet: {string.Join(", ", outcome.Failures.Select(failure => failure.Message))}");
    }

    /// <summary>A file nothing is wrong with, and a folder it can go to. The folder is there already, because one file is not enough for a new one.</summary>
    protected void MakeOrdinary()
    {
        Box.WriteOld(Ordinary, "en almindelig fil");
        Directory.CreateDirectory(Box.In(OrdinaryTarget));
    }

    /// <summary>The three files most tests move: a.txt, b.txt and c.txt with their own content. Also makes <see cref="Ordinary"/>, which is not in the items.</summary>
    protected TidyItem[] ThreeFiles()
    {
        foreach (var name in new[] { "a.txt", "b.txt", "c.txt" })
        {
            Box.WriteOld(name, $"indhold af {name}");
        }

        MakeOrdinary();
        return [Move("a.txt"), Move("b.txt"), Move("c.txt")];
    }

    /// <summary>One item for each file in the root: most to a folder that has files with the same names, some to the bin.</summary>
    protected IReadOnlyList<TidyItem> RandomItems(int seed)
    {
        var random = new Random(seed * 7919);
        string[] targets = [.. RandomTree.Subfolders, "dokumenter", "Nyt", "Et navn med æøå", "nyt"];
        var items = new DirectoryInfo(Box.Root).GetFiles()
            .Select(file => random.Next(8) == 0
                ? new TidyItem(file.FullName, TidyAction.Recycle, null, "", false)
                : new TidyItem(file.FullName, TidyAction.Move, targets[random.Next(targets.Length)], "", true))
            .ToArray();
        random.Shuffle(items);
        return items;
    }

    protected IReadOnlyList<string> AllContents() => Tree.Contents(Box.Root, Box.Bin);

    /// <summary>Everything in the sandbox except the program's own data.</summary>
    protected IReadOnlyDictionary<string, string> Everything() =>
        Tree.Of(Box.Path).Where(file => !file.Key.StartsWith("data\\", StringComparison.Ordinal)).ToDictionary(StringComparer.Ordinal);

    /// <summary>What is beside the root. The bin is left out, because files are meant to go there.</summary>
    protected IReadOnlyDictionary<string, string> Outside() =>
        Everything().Where(file => !file.Key.StartsWith("hjem\\bruger\\Rodet mappe\\", StringComparison.Ordinal) && !file.Key.StartsWith("papirkurv\\", StringComparison.Ordinal))
            .ToDictionary(StringComparer.Ordinal);
}
