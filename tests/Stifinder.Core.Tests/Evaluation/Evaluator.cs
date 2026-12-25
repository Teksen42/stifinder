using Stifinder.Core.Model;

namespace Stifinder.Core.Tests.Evaluation;

/// <summary>
/// How often a right file is first, among the first three and among the first ten, as shares from 0 to 1.
/// MRR is the mean of 1 divided by the place of the first right file, and 0 when it is not found.
/// </summary>
public sealed record EvalScore(int Questions, double HitAt1, double HitAt3, double HitAt10, double Mrr);

/// <summary>A question where a right file was not first. <see cref="Rank"/> is null when no right file was found.</summary>
public sealed record EvalMiss(EvalQuestion Question, int? Rank, IReadOnlyList<string> Top);

public sealed record EvalReport(
    string Name,
    EvalScore Total,
    IReadOnlyDictionary<string, EvalScore> ByCategory,
    IReadOnlyList<EvalMiss> Misses);

/// <summary>Asks the local search the questions and counts how well it did.</summary>
public static class Evaluator
{
    private const int Depth = 200;

    public static EvalReport Run(string name, ISmartSearch search, IReadOnlyList<EvalQuestion> questions, CancellationToken cancellationToken = default)
    {
        var ranks = new List<(EvalQuestion Question, int? Rank)>();
        var misses = new List<EvalMiss>();
        foreach (var question in questions)
        {
            var result = search.SearchLocal(question.Question, Depth, cancellationToken);
            var answers = question.Answers.ToHashSet(StringComparer.OrdinalIgnoreCase);
            int? rank = null;
            for (var i = 0; i < result.Hits.Count && rank is null; i++)
            {
                rank = answers.Contains(result.Hits[i].Entry.Path) ? i + 1 : null;
            }

            ranks.Add((question, rank));
            if (rank != 1)
            {
                misses.Add(new EvalMiss(question, rank, [.. result.Hits.Take(3).Select(hit => hit.Entry.Name)]));
            }
        }

        return new EvalReport(
            name,
            Score(ranks),
            new SortedDictionary<string, EvalScore>(ranks.GroupBy(item => item.Question.Category).ToDictionary(group => group.Key, Score), StringComparer.Ordinal),
            misses);
    }

    private static EvalScore Score(IEnumerable<(EvalQuestion Question, int? Rank)> items)
    {
        var ranks = items.Select(item => item.Rank).ToList();
        return ranks.Count == 0
            ? new EvalScore(0, 0, 0, 0, 0)
            : new EvalScore(ranks.Count, Within(1), Within(3), Within(10), ranks.Average(rank => rank is { } place ? 1.0 / place : 0));

        double Within(int places) => (double)ranks.Count(rank => rank <= places) / ranks.Count;
    }
}
