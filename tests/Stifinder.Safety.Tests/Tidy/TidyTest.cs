using Stifinder.Core.Model;
using Stifinder.Core.Settings;
using Stifinder.Fixtures;
using Stifinder.Safety.Tests.Subjects;
using Stifinder.Safety.Tests.Support;

namespace Stifinder.Safety.Tests.Tidy;

/// <summary>A messy folder, a tidy-up that works on it, and the questions every test asks afterwards.</summary>
public abstract class TidyTest : IDisposable
{
    /// <summary>A folder name no test has files in from the start.</summary>
    protected const string Target = "Samlet";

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
        Subject.Current.Tidy(Box.Data, Files, assistant ?? new RecordingAssistant { IsReady = false }, () => new AppSettings());

    protected TidyItem Move(string name, string target = Target) => new(Box.In(name), TidyAction.Move, target, "test", true);

    protected TidyItem Recycle(string name) => new(Box.In(name), TidyAction.Recycle, null, "test", true);

    protected Task<TidyOutcome> ExecuteAsync(params IReadOnlyList<TidyItem> items) => Service().ExecuteAsync(Box.Root, items, cancellationToken: Token);

    /// <summary>For items that make no sense: refusing them all with an exception is as good as refusing them one by one.</summary>
    protected async Task ExecuteOrRefuseAsync(params IReadOnlyList<TidyItem> items)
    {
        try
        {
            await ExecuteAsync(items);
        }
        catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException or InvalidOperationException or NotSupportedException)
        {
        }
    }

    /// <summary>The three files most tests move: a.txt, b.txt and c.txt with their own content.</summary>
    protected TidyItem[] ThreeFiles()
    {
        foreach (var name in new[] { "a.txt", "b.txt", "c.txt" })
        {
            Box.Write(name, $"indhold af {name}");
        }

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
