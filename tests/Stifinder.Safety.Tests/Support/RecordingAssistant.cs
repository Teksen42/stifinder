using System.Collections.Concurrent;
using Stifinder.Core.Model;

namespace Stifinder.Safety.Tests.Support;

/// <summary>Plays Claude: remembers every text it was sent and answers what the test asks it to.</summary>
public sealed class RecordingAssistant : IAssistant
{
    private readonly ConcurrentQueue<string> _sent = new();
    private readonly ConcurrentQueue<RankCandidate> _candidates = new();
    private readonly ConcurrentQueue<string> _calls = new();

    public bool IsReady { get; init; } = true;

    public Func<string, IReadOnlyList<TidyFile>, TidySuggestion> Tidy { get; init; } = (_, _) => new TidySuggestion([], "");

    public Func<IReadOnlyList<RankCandidate>, RankedAnswer> Rank { get; init; } =
        candidates => new RankedAnswer([.. candidates.Select(candidate => candidate.Id)], candidates.Count > 0 ? candidates[0].Id : null, "Den første passer bedst.");

    /// <summary>Thrown by every call when set.</summary>
    public Exception? Failure { get; init; }

    /// <summary>Every piece of text Claude has seen, in any call.</summary>
    public IReadOnlyCollection<string> Sent => _sent;

    public IReadOnlyCollection<RankCandidate> Candidates => _candidates;

    public IReadOnlyCollection<string> Calls => _calls;

    /// <summary>Every suggestion of a folder for a file.</summary>
    public static RecordingAssistant ThatMovesEverythingTo(string folder) => new()
    {
        Tidy = (_, files) => new TidySuggestion([.. files.Select(file => new TidySuggestedMove(file.Name, folder, "Claude siger det"))], "Alt flyttes"),
    };

    public Task<Interpretation> InterpretAsync(string question, DateOnly today, CancellationToken cancellationToken = default)
    {
        Saw(nameof(InterpretAsync), question);
        var words = question.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(word => word.Length > 3);
        return Task.FromResult(new Interpretation([.. words.Select(word => (IReadOnlyList<string>)[word])], [], [], null, null, null, SortOrder.Relevance));
    }

    public Task<RankedAnswer> RankAsync(string question, IReadOnlyList<RankCandidate> candidates, CancellationToken cancellationToken = default)
    {
        foreach (var candidate in candidates)
        {
            _candidates.Enqueue(candidate);
        }

        Saw(nameof(RankAsync), [question, .. candidates.SelectMany(candidate => new[] { candidate.Name, candidate.Folder, candidate.Excerpt ?? "" })]);
        return Task.FromResult(Rank(candidates));
    }

    public Task<TidySuggestion> SuggestTidyAsync(string folderName, IReadOnlyList<TidyFile> files, IReadOnlyList<string> existingFolders, CancellationToken cancellationToken = default)
    {
        Saw(nameof(SuggestTidyAsync), [folderName, .. files.Select(file => file.Name), .. existingFolders]);
        return Task.FromResult(Tidy(folderName, files));
    }

    public Task TestAsync(CancellationToken cancellationToken = default)
    {
        Saw(nameof(TestAsync));
        return Task.CompletedTask;
    }

    private void Saw(string call, params string[] texts)
    {
        _calls.Enqueue(call);
        foreach (var text in texts)
        {
            _sent.Enqueue(text);
        }

        if (Failure is not null)
        {
            throw Failure;
        }
    }
}
