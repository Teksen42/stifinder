using System.Diagnostics;
using Stifinder.Core.Model;

namespace Stifinder.Core.Search;

/// <summary>
/// Ranks the files in the index against a query. Names and folders are searched in memory; the text inside the
/// files is searched by the index. Safe to use from several threads.
/// </summary>
/// <param name="index">Where the files come from.</param>
/// <param name="time">The clock used to tell new files from old. The computer's own when left out.</param>
public sealed class SearchEngine(IFileIndex index, TimeProvider? time = null)
{
    /// <summary>Snippets mean reading text from the index, so only the hits people look at first get one.</summary>
    private const int SnippetCount = 30;

    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly NameIndex.Builder _builder = new();
    private readonly Lock _gate = new();
    private volatile NameIndex? _names;

    /// <summary>
    /// Works through all names now, and makes the reading of questions ready, so the first search is as fast as the next
    /// ones. Call it from a background thread when the index has been loaded. It costs nothing when it has been done already.
    /// </summary>
    public void Prepare() => Parallel.Invoke(QueryParser.Prepare, () => Names());

    public SearchResult Search(SearchQuery query, int limit = 200, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        var started = Stopwatch.GetTimestamp();
        cancellationToken.ThrowIfCancellationRequested();
        if ((query.IsEmpty && query.Sort == SortOrder.Relevance) || limit <= 0)
        {
            return new SearchResult(query, [], 0, Stopwatch.GetElapsedTime(started));
        }

        var names = Names();
        using var search = new Ranking(names, index, query, _time.GetUtcNow().UtcDateTime, cancellationToken);
        var (ranked, total) = search.Run(limit);
        var hits = new List<SearchHit>(ranked.Count);
        for (var i = 0; i < ranked.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            hits.Add(search.Describe(ranked[i], withSnippet: i < SnippetCount));
        }

        return new SearchResult(search.Query, hits, total, Stopwatch.GetElapsedTime(started));
    }

    /// <summary>The names, worked out again only when the index has changed.</summary>
    private NameIndex Names()
    {
        // The version is read first: if files change right after, the next search sees a new version and builds again.
        var version = index.Version;
        if (_names is { } current && current.Version == version)
        {
            return current;
        }

        lock (_gate)
        {
            if (_names is { } built && built.Version == version)
            {
                return built;
            }

            return _names = _builder.Build(index.Snapshot(), version);
        }
    }
}
