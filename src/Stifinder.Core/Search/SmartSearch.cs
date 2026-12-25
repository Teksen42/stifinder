using System.Diagnostics;
using System.Text.RegularExpressions;
using Stifinder.Core.Indexing;
using Stifinder.Core.Model;
using Stifinder.Core.Settings;

namespace Stifinder.Core.Search;

/// <summary>
/// The search the window uses. The local search always runs. When there is a key, Claude reads the question, and
/// then puts the best candidates in order. Whatever goes wrong with Claude, the user gets the local answer.
/// </summary>
public sealed partial class SmartSearch(
    SearchEngine engine,
    QueryParser parser,
    IFileIndex index,
    IAssistant assistant,
    Func<AppSettings> settings,
    TimeProvider? time = null) : ISmartSearch
{
    private const int MostHits = 200;
    private const int MostCandidates = 40;
    private const int ExcerptLength = 300;
    private readonly TimeProvider _time = time ?? TimeProvider.System;

    /// <summary>How long Claude gets for both questions together.</summary>
    internal TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(12);

    public SearchResult SearchLocal(string question, int limit = MostHits, CancellationToken cancellationToken = default) =>
        engine.Search(parser.Parse(question, Now), limit, cancellationToken);

    public async Task<SmartAnswer> AskAsync(string question, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(question);
        var started = Stopwatch.GetTimestamp();
        var local = await Task.Run(() => SearchLocal(question, MostHits, cancellationToken), cancellationToken).ConfigureAwait(false);
        var safeQuestion = Gaps().Replace(CprMasker.MaskForSending(question).Replace(CprMasker.Replacement, " ", StringComparison.Ordinal), " ").Trim();
        if (safeQuestion.Length == 0 || !assistant.IsReady)
        {
            return new SmartAnswer(local, false, null, null, null);
        }

        using var timeout = new CancellationTokenSource(Timeout);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, cancellationToken);
        try
        {
            return await AskClaudeAsync(question, safeQuestion, local, started, either.Token).ConfigureAwait(false);
        }
        catch (Exception) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return Fallback(local, "Claude brugte for lang tid.");
        }
        catch (AssistantException e)
        {
            return Fallback(local, Explain(e.Error));
        }
        catch (Exception)
        {
            // Claude is extra help. No kind of failure there may take the search away from the user.
            return Fallback(local, Explain(AssistantError.Other));
        }
    }

    private DateTime Now => _time.GetLocalNow().DateTime;

    private async Task<SmartAnswer> AskClaudeAsync(string question, string safeQuestion, SearchResult local, long started, CancellationToken cancellationToken)
    {
        // WaitAsync as well as the token: an assistant that does not listen must not keep the user waiting.
        var interpretation = await assistant
            .InterpretAsync(safeQuestion, DateOnly.FromDateTime(Now), cancellationToken)
            .WaitAsync(cancellationToken).ConfigureAwait(false);
        var query = parser.FromInterpretation(question, interpretation);
        var read = await Task.Run(() => engine.Search(query, MostHits, cancellationToken), cancellationToken).ConfigureAwait(false);
        var merged = Merge(read.Hits, local.Hits);
        if (merged.Count == 0)
        {
            return new SmartAnswer(local, true, null, null, null);
        }

        var candidates = merged.Take(MostCandidates).Select(Candidate).ToList();
        var ranked = await assistant.RankAsync(safeQuestion, candidates, cancellationToken).WaitAsync(cancellationToken).ConfigureAwait(false);

        // Only files that were offered count, whatever the answer says.
        var offered = merged.Take(MostCandidates).ToDictionary(hit => hit.Entry.Id);
        var best = ranked.BestId is { } id && offered.ContainsKey(id) ? ranked.BestId : null;
        var order = ranked.OrderedIds.Where(offered.ContainsKey).ToList();
        if (best is not null)
        {
            order.Insert(0, best.Value);
        }

        if (order.Count == 0 && ranked.OrderedIds.Count > 0)
        {
            throw new AssistantException(AssistantError.BadAnswer, "None of the files in the answer were offered.");
        }

        order = [.. order.Distinct()];
        var chosen = order.ToHashSet();
        var hits = order.Select(chosenId => offered[chosenId]).Concat(merged.Where(hit => !chosen.Contains(hit.Entry.Id))).Take(MostHits).ToList();
        var total = Math.Max(merged.Count, Math.Max(read.TotalMatches, local.TotalMatches));
        var result = new SearchResult(read.Hits.Count > 0 ? query : local.Query, hits, total, Stopwatch.GetElapsedTime(started));
        return new SmartAnswer(result, true, string.IsNullOrWhiteSpace(ranked.Explanation) ? null : ranked.Explanation.Trim(), best, null);
    }

    /// <summary>One list from two. A file near the top of both comes first.</summary>
    private static List<SearchHit> Merge(IReadOnlyList<SearchHit> read, IReadOnlyList<SearchHit> local)
    {
        var points = new Dictionary<long, (double Points, SearchHit Hit)>();
        foreach (var hits in (IReadOnlyList<SearchHit>[])[read, local])
        {
            for (var i = 0; i < hits.Count; i++)
            {
                var id = hits[i].Entry.Id;
                var (before, hit) = points.GetValueOrDefault(id, (0, hits[i]));
                points[id] = (before + (1.0 / (10 + i)), hit);
            }
        }

        return [.. points.Values.OrderByDescending(item => item.Points).ThenBy(item => item.Hit.Entry.Path, StringComparer.Ordinal).Select(item => item.Hit)];
    }

    private RankCandidate Candidate(SearchHit hit)
    {
        var entry = hit.Entry;
        string? excerpt = null;
        if (settings().AiMaySeeExcerpts && (hit.Snippet ?? index.GetText(entry.Id)) is { } text)
        {
            excerpt = CprMasker.MaskForSending(hit.Snippet ?? Snippets.Beginning(text, ExcerptLength));
        }

        var modified = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(entry.ModifiedUtc, DateTimeKind.Utc), _time.LocalTimeZone));
        return new RankCandidate(entry.Id, CprMasker.MaskForSending(entry.Name), CprMasker.MaskForSending(UserFolder().Replace(entry.Directory, "")), entry.Kind, modified, excerpt);
    }

    private static SmartAnswer Fallback(SearchResult local, string notice) =>
        new(local, false, null, null, notice + " Her er det, din egen computer fandt.");

    private static string Explain(AssistantError error) => error switch
    {
        AssistantError.NoKey => "Der mangler en nøgle til Claude.",
        AssistantError.InvalidKey => "Claude kender ikke nøglen. Ret den under Indstillinger.",
        AssistantError.NoCredit => "Der er ikke flere penge på din konto hos Anthropic.",
        AssistantError.RateLimited => "Claude har for travlt lige nu.",
        AssistantError.Offline => "Der er ingen forbindelse til Claude.",
        AssistantError.Refused => "Claude ville ikke svare på det spørgsmål.",
        AssistantError.BadAnswer => "Claude svarede noget, der ikke gav mening.",
        _ => "Claude kunne ikke svare.",
    };

    /// <summary>The start of a path up to and including the name of the Windows user, which Claude has no use for.</summary>
    [GeneratedRegex(@"^[A-Za-z]:\\Users\\[^\\]+\\?", RegexOptions.CultureInvariant)]
    private static partial Regex UserFolder();

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex Gaps();
}
