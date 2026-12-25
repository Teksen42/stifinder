using Stifinder.Core.Model;

namespace Stifinder.Cli.Measuring;

/// <summary>Asks every question in the world of the person it belongs to.</summary>
internal static class Measurement
{
    /// <summary>How far down the list a file still counts for the reciprocal rank and is given a place among the misses.</summary>
    public const int Depth = 50;

    public static async Task<MeasureRun> RunAsync(
        IReadOnlyList<EvalFile> files,
        IReadOnlyList<EvalQuestion> questions,
        Func<IFileIndex, ISmartSearch> createSearch,
        bool useAi,
        Action<int>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var results = new List<QuestionResult>();
        var baseline = new List<QuestionScore>();
        var baselineWithoutSmallWords = new List<QuestionScore>();
        var fewestFiles = int.MaxValue;
        var mostFiles = 0;
        foreach (var person in questions.GroupBy(question => question.Person))
        {
            var own = files.Where(file => file.Person == person.Key).ToList();
            var count = own.Count(file => file.Kind != FileKind.Folder);
            (fewestFiles, mostFiles) = (Math.Min(fewestFiles, count), Math.Max(mostFiles, count));
            using var world = new WorldIndex(own);
            var search = createSearch(world);

            // The first search pays for starting up, which would land on whichever question came first.
            _ = search.SearchLocal("opvarmning", Depth, cancellationToken);
            foreach (var question in person)
            {
                cancellationToken.ThrowIfCancellationRequested();
                results.Add(await AskAsync(world, search, question, useAi, cancellationToken));
                if (question.HasAnswer)
                {
                    baseline.Add(Baseline(world, question, withoutSmallWords: false));
                    baselineWithoutSmallWords.Add(Baseline(world, question, withoutSmallWords: true));
                }

                progress?.Invoke(results.Count);
            }
        }

        return new(results, baseline, baselineWithoutSmallWords, results.Count == 0 ? 0 : fewestFiles, mostFiles);
    }

    private static async Task<QuestionResult> AskAsync(WorldIndex world, ISmartSearch search, EvalQuestion question, bool useAi, CancellationToken cancellationToken)
    {
        var began = TimeProvider.System.GetTimestamp();
        var answer = useAi
            ? await search.AskAsync(question.Question, cancellationToken)
            : new SmartAnswer(search.SearchLocal(question.Question, Depth, cancellationToken), false, null, null, null);
        var time = TimeProvider.System.GetElapsedTime(began);
        var hits = answer.Result.Hits.Take(Depth).ToList();
        return new(
            question,
            [.. hits.Select(hit => world.IdOf(hit.Entry))],
            hits.Count > 0 ? hits[0].Entry.Name : null,
            hits.Count > 0 && hits[0].Entry.IsFolder,
            hits.Count > 0 ? hits[0].Score : 0,
            time,
            answer.UsedAi,
            answer.Notice,
            answer is { UsedAi: true, BestFileId: not null },
            answer.Result.NothingFits);
    }

    private static QuestionScore Baseline(WorldIndex world, EvalQuestion question, bool withoutSmallWords) =>
        QuestionScore.Of(question, [.. WindowsNameSearch.Search(world.Snapshot(), question.Question, withoutSmallWords).Take(Depth).Select(world.IdOf)]);
}

/// <param name="Baseline">Scores for the questions that have an answer, in the same order as <paramref name="Results"/>.</param>
internal sealed record MeasureRun(
    IReadOnlyList<QuestionResult> Results,
    IReadOnlyList<QuestionScore> Baseline,
    IReadOnlyList<QuestionScore> BaselineWithoutSmallWords,
    int FewestFiles,
    int MostFiles);
