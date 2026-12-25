using Stifinder.Core.Model;

namespace Stifinder.Cli;

/// <summary>Used unless the user has written --ai, so a command without it can never call Claude or read the key.</summary>
internal sealed class NoAssistant : IAssistant
{
    public bool IsReady => false;

    public Task<Interpretation> InterpretAsync(string question, DateOnly today, CancellationToken cancellationToken = default) =>
        Task.FromException<Interpretation>(Off());

    public Task<RankedAnswer> RankAsync(string question, IReadOnlyList<RankCandidate> candidates, CancellationToken cancellationToken = default) =>
        Task.FromException<RankedAnswer>(Off());

    public Task<TidySuggestion> SuggestTidyAsync(string folderName, IReadOnlyList<TidyFile> files, IReadOnlyList<string> existingFolders, CancellationToken cancellationToken = default) =>
        Task.FromException<TidySuggestion>(Off());

    public Task TestAsync(CancellationToken cancellationToken = default) => Task.FromException(Off());

    private static AssistantException Off() => new(AssistantError.NoKey, "Claude er ikke slået til. Skriv --ai for at bruge den.");
}
