using Stifinder.Core.Model;

namespace Stifinder.Cli.Measuring;

/// <summary>Counts the calls on their way to Claude.</summary>
internal sealed class CountingAssistant(IAssistant inner) : IAssistant
{
    private int _calls;
    private int _failed;

    public int Calls => _calls;

    public int Failed => _failed;

    public bool IsReady => inner.IsReady;

    public Task<Interpretation> InterpretAsync(string question, DateOnly today, CancellationToken cancellationToken = default) =>
        CountAsync(inner.InterpretAsync(question, today, cancellationToken));

    public Task<RankedAnswer> RankAsync(string question, IReadOnlyList<RankCandidate> candidates, CancellationToken cancellationToken = default) =>
        CountAsync(inner.RankAsync(question, candidates, cancellationToken));

    public Task<TidySuggestion> SuggestTidyAsync(string folderName, IReadOnlyList<TidyFile> files, IReadOnlyList<string> existingFolders, CancellationToken cancellationToken = default) =>
        CountAsync(inner.SuggestTidyAsync(folderName, files, existingFolders, cancellationToken));

    public Task TestAsync(CancellationToken cancellationToken = default) => inner.TestAsync(cancellationToken);

    private async Task<T> CountAsync<T>(Task<T> call)
    {
        Interlocked.Increment(ref _calls);
        try
        {
            return await call;
        }
        catch
        {
            Interlocked.Increment(ref _failed);
            throw;
        }
    }
}
