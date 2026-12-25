using Stifinder.Core.Model;
using Stifinder.Core.Settings;
using Stifinder.Core.Text;

namespace Stifinder.Safety.Tests.Toys;

internal sealed class ToySearch(IFileIndex index, IAssistant assistant, Func<AppSettings> settings) : ISmartSearch
{
    public SearchResult SearchLocal(string question, int limit = 200, CancellationToken cancellationToken = default)
    {
        var words = TextNormalizer.Words(question).Where(word => word.Length > 2).ToList();
        var texts = words.Count == 0 ? new Dictionary<long, double>() : index.SearchContent(words);
        var hits = index.Snapshot()
            .Select(file => (File: file, Score: texts.GetValueOrDefault(file.Id) + TextNormalizer.Words(file.Name).Intersect(words).Count()))
            .Where(hit => hit.Score > 0)
            .OrderByDescending(hit => hit.Score)
            .Select(hit => new SearchHit(hit.File, hit.Score, [], null, [], ""))
            .ToList();
        return new SearchResult(SearchQuery.Empty with { Raw = question }, [.. hits.Take(limit)], hits.Count, TimeSpan.Zero);
    }

    public async Task<SmartAnswer> AskAsync(string question, CancellationToken cancellationToken = default)
    {
        var local = SearchLocal(question, cancellationToken: cancellationToken);
        if (!assistant.IsReady || local.Hits.Count == 0)
        {
            return new SmartAnswer(local, false, null, null, null);
        }

        try
        {
            var candidates = local.Hits.Take(20).Select(hit => new RankCandidate(
                hit.Entry.Id,
                ToyMasker.Mask(hit.Entry.Name),
                ToyMasker.Mask(hit.Entry.Directory),
                hit.Entry.Kind,
                DateOnly.FromDateTime(hit.Entry.ModifiedUtc),
                settings().AiMaySeeExcerpts && index.GetText(hit.Entry.Id) is { } text ? ToyMasker.Mask(text)[..Math.Min(text.Length, 300)] : null)).ToList();
            var answer = await assistant.RankAsync(ToyMasker.Mask(question), candidates, cancellationToken);
            var best = local.Hits.FirstOrDefault(hit => hit.Entry.Id == answer.BestId)?.Entry.Id;
            var order = answer.OrderedIds.Distinct().ToList();
            var hits = local.Hits.OrderBy(hit => order.IndexOf(hit.Entry.Id) is >= 0 and var place ? place : int.MaxValue).ToList();
            return new SmartAnswer(local with { Hits = hits }, true, answer.Explanation, best, null);
        }
        catch (AssistantException e)
        {
            return new SmartAnswer(local, false, null, null, $"Claude kunne ikke svare: {e.Error}");
        }
    }
}
