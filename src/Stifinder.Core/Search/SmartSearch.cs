using System.Diagnostics;
using System.Text.RegularExpressions;
using Stifinder.Core.Indexing;
using Stifinder.Core.Model;
using Stifinder.Core.Settings;
using static Stifinder.Core.Text.Speech;

namespace Stifinder.Core.Search;

/// <summary>
/// The search the window uses. The local search always runs. When there is a key, Claude reads the question and
/// puts the best candidates in order. Whatever goes wrong with Claude, the user gets the local answer.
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
    private const int NearTheTop = 3;
    private readonly TimeProvider _time = time ?? TimeProvider.System;

    /// <summary>How long Claude gets for all the questions together.</summary>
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
            return Fallback(local, Say("Claude brugte for lang tid.", "Claude took too long."));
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

    /// <summary>
    /// Asks for the best of the local files and for a better way to search at the same time, because one after the other
    /// takes twice as long. When the better search agrees on the file, that is the answer. Otherwise Claude is asked once
    /// more, now with the files of both.
    /// </summary>
    private async Task<SmartAnswer> AskClaudeAsync(string question, string safeQuestion, SearchResult local, long started, CancellationToken cancellationToken)
    {
        // WaitAsync as well as the token: an assistant that does not listen must not keep the user waiting.
        var interpreting = assistant.InterpretAsync(safeQuestion, DateOnly.FromDateTime(Now), cancellationToken).WaitAsync(cancellationToken);
        var choosing = local.Hits.Count == 0 ? Task.FromResult<Ranking?>(null) : RankAsync(safeQuestion, local.Hits, cancellationToken);
        await Task.WhenAll(interpreting, choosing).ConfigureAwait(false);

        var query = parser.FromInterpretation(question, await interpreting.ConfigureAwait(false));
        var read = await Task.Run(() => engine.Search(query, MostHits, cancellationToken), cancellationToken).ConfigureAwait(false);
        var merged = Merge(read.Hits, local.Hits);
        if (merged.Count == 0)
        {
            return new SmartAnswer(local, true, null, null, null);
        }

        var ranking = await choosing.ConfigureAwait(false);
        if (ranking is null || !(IsAgreed(ranking, read) || merged.Take(MostCandidates).All(hit => ranking.Offered.ContainsKey(hit.Entry.Id))))
        {
            ranking = (await RankAsync(safeQuestion, merged, cancellationToken).ConfigureAwait(false))!;
        }

        var chosen = ranking.Order.ToHashSet();
        var hits = ranking.Order.Select(id => ranking.Offered[id]).Concat(merged.Where(hit => !chosen.Contains(hit.Entry.Id))).Take(MostHits).ToList();
        var total = Math.Max(merged.Count, Math.Max(read.TotalMatches, local.TotalMatches));
        var result = new SearchResult(read.Hits.Count > 0 ? query : local.Query, hits, total, Stopwatch.GetElapsedTime(started));
        return new SmartAnswer(result, true, ranking.Explanation, ranking.Best, null);
    }

    private static bool IsAgreed(Ranking ranking, SearchResult read) =>
        ranking.Best is { } best && read.Hits.Take(NearTheTop).Any(hit => hit.Entry.Id == best);

    private async Task<Ranking?> RankAsync(string safeQuestion, IReadOnlyList<SearchHit> hits, CancellationToken cancellationToken)
    {
        var offered = hits.Take(MostCandidates).ToDictionary(hit => hit.Entry.Id);
        var candidates = hits.Take(MostCandidates).Select(Candidate).ToList();
        var ranked = await assistant.RankAsync(safeQuestion, candidates, cancellationToken).WaitAsync(cancellationToken).ConfigureAwait(false);

        // Only files that were offered count, whatever the answer says.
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

        return new Ranking(offered, [.. order.Distinct()], best, string.IsNullOrWhiteSpace(ranked.Explanation) ? null : ranked.Explanation.Trim());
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
        new(local, false, null, null, notice + Say(" Her er det, din egen computer fandt.", " Here is what your own computer found."));

    private static string Explain(AssistantError error) => error switch
    {
        AssistantError.NoKey => Say("Der mangler en nøgle til Claude.", "A key for Claude is missing."),
        AssistantError.InvalidKey => Say("Claude kender ikke nøglen. Ret den under Indstillinger.", "Claude does not know the key. Correct it under Settings."),
        AssistantError.NoCredit => Say("Der er ikke flere penge på din konto hos Anthropic.", "There is no more money in your Anthropic account."),
        AssistantError.RateLimited => Say("Claude har for travlt lige nu.", "Claude is too busy right now."),
        AssistantError.Offline => Say("Der er ingen forbindelse til Claude.", "There is no connection to Claude."),
        AssistantError.Refused => Say("Claude ville ikke svare på det spørgsmål.", "Claude would not answer that question."),
        AssistantError.BadAnswer => Say("Claude svarede noget, der ikke gav mening.", "Claude's answer did not make sense."),
        _ => Say("Claude kunne ikke svare.", "Claude could not answer."),
    };

    private sealed record Ranking(IReadOnlyDictionary<long, SearchHit> Offered, IReadOnlyList<long> Order, long? Best, string? Explanation);

    /// <summary>The start of a path up to and including the name of the Windows user, which Claude has no use for.</summary>
    [GeneratedRegex(@"^[A-Za-z]:\\Users\\[^\\]+\\?", RegexOptions.CultureInvariant)]
    private static partial Regex UserFolder();

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex Gaps();
}
