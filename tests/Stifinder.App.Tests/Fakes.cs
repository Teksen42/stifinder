using System.Collections.Concurrent;
using Stifinder.App.Navigation;
using Stifinder.App.ViewModels;
using Stifinder.Core.Model;

namespace Stifinder.App.Tests;

internal static class Make
{
    public static FileEntry Entry(long id, string name) => new(
        id, @"C:\x\" + name, name, @"C:\x", Path.GetExtension(name).TrimStart('.'), FileKinds.FromExtension(Path.GetExtension(name)),
        1000, new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc), new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc), ContentState.Indexed);

    public static SearchHit Hit(long id, string? name = null) => new(Entry(id, name ?? $"fil{id}.pdf"), 1.0 / id, [], null, [], "Navnet passer");

    public static SearchResult Result(string question, params long[] ids) =>
        new(SearchQuery.Empty with { Raw = question }, [.. ids.Select(id => Hit(id))], ids.Length, TimeSpan.FromMilliseconds(3));

    public static SearchResult WithFit(this SearchResult result, double? fit) => result with { Hits = [.. result.Hits.Select(hit => hit with { Fit = fit })] };
}

internal sealed class FakeSearch : ISmartSearch
{
    public Dictionary<string, long[]> Local { get; } = [];

    /// <summary>How well the first file answers the question. Null when it does not matter.</summary>
    public double? Fit { get; set; }

    /// <summary>How the questions are understood, when it matters.</summary>
    public SearchQuery? Query { get; set; }

    public ConcurrentDictionary<string, ManualResetEventSlim> Gates { get; } = [];

    public ConcurrentDictionary<string, CancellationToken> LocalTokens { get; } = [];

    public ConcurrentQueue<string> LocalCalls { get; } = [];

    public Dictionary<string, TaskCompletionSource<SmartAnswer>> Answers { get; } = [];

    public List<(string Question, CancellationToken Token)> Asked { get; } = [];

    // Ignores the token on purpose: a search that comes back late must still not be shown.
    public SearchResult SearchLocal(string question, int limit = 200, CancellationToken cancellationToken = default)
    {
        LocalCalls.Enqueue(question);
        LocalTokens[question] = cancellationToken;
        if (Gates.TryGetValue(question, out var gate))
        {
            gate.Wait(TimeSpan.FromSeconds(10), CancellationToken.None);
        }

        var result = Make.Result(question, Local.GetValueOrDefault(question, [])).WithFit(Fit);
        return Query is null ? result : result with { Query = Query with { Raw = question } };
    }

    public Task<SmartAnswer> AskAsync(string question, CancellationToken cancellationToken = default)
    {
        Asked.Add((question, cancellationToken));
        return Answers[question].Task;
    }

    public TaskCompletionSource<SmartAnswer> Expect(string question) => Answers[question] = new();
}

internal sealed class FakeAssistant : IAssistant
{
    public bool IsReady { get; set; } = true;

    public Task<Interpretation> InterpretAsync(string question, DateOnly today, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<RankedAnswer> RankAsync(string question, IReadOnlyList<RankCandidate> candidates, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<TidySuggestion> SuggestTidyAsync(string folderName, IReadOnlyList<TidyFile> files, IReadOnlyList<string> existingFolders, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Exception? TestError { get; set; }

    public Task TestAsync(CancellationToken cancellationToken = default) => TestError is null ? Task.CompletedTask : Task.FromException(TestError);
}

internal sealed class FakeHost : IWindowHost
{
    public List<Location> Visited { get; } = [];

    public List<string> Opened { get; } = [];

    public List<string> Messages { get; } = [];

    public bool AiHintDismissed { get; set; }

    public HashSet<string> ClosedNotes { get; } = [];

    public bool IsTidyNoteClosed(string journalId) => ClosedNotes.Contains(journalId);

    public void CloseTidyNote(string journalId) => ClosedNotes.Add(journalId);

    public IntPtr Handle => IntPtr.Zero;

    public void Go(Location location) => Visited.Add(location);

    public void Open(string path) => Opened.Add(path);

    public void Tell(string message, string? actionText = null, Action? action = null) => Messages.Add(message);

    public Action LetGo { get; init; } = () => { };

    public void LetGoOfFiles() => LetGo();

    public void OnUiThread(Action action) => action();

    public string FriendlyPath(string path) => path;
}
