using System.Diagnostics;
using Stifinder.Core.Model;
using Stifinder.Core.Search;

namespace Stifinder.Core.Evaluation;

/// <summary>
/// What the search is measured against: every word typed must be in the file name, and the newest file comes first.
/// That is about what the search box in Windows does with names.
/// </summary>
/// <param name="index">Where the files come from.</param>
/// <param name="withoutFiller">Helps it by leaving out words such as "find" and "min", which a Windows user would not type.</param>
public sealed class FileNameSearch(IFileIndex index, bool withoutFiller = false) : ISmartSearch
{
    public SearchResult SearchLocal(string question, int limit = 200, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(question);
        var started = Stopwatch.GetTimestamp();
        var words = question.Split([' ', ',', '?', '!'], StringSplitOptions.RemoveEmptyEntries)
            .Where(word => !withoutFiller || !FillerWords.Contains(Text.TextNormalizer.Normalize(word)))
            .ToList();
        var files = words.Count == 0
            ? []
            : index.Snapshot()
                .Where(entry => words.All(word => entry.Name.Contains(word, StringComparison.CurrentCultureIgnoreCase)))
                .OrderByDescending(entry => entry.ModifiedUtc)
                .ToList();
        return new SearchResult(
            SearchQuery.Empty with { Raw = question },
            [.. files.Take(limit).Select(entry => new SearchHit(entry, 1, [], null, [], ""))],
            files.Count,
            Stopwatch.GetElapsedTime(started));
    }

    public Task<SmartAnswer> AskAsync(string question, CancellationToken cancellationToken = default) =>
        Task.FromResult(new SmartAnswer(SearchLocal(question, 200, cancellationToken), false, null, null, null));
}
