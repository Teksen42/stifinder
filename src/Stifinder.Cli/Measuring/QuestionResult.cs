namespace Stifinder.Cli.Measuring;

/// <summary>What the search answered to one question.</summary>
/// <param name="Ranked">File ids, the best first. Null is a folder.</param>
/// <param name="Names">What the hits are called, in the same order.</param>
/// <param name="TopScore">The score of the first hit, or 0 when there is none.</param>
/// <param name="PickedByAi">True when Claude pointed at a file.</param>
internal sealed record QuestionResult(
    EvalQuestion Question,
    IReadOnlyList<string?> Ranked,
    IReadOnlyList<string> Names,
    double TopScore,
    TimeSpan Time,
    bool UsedAi,
    string? Notice,
    bool PickedByAi);

/// <summary>Whether the search shows that it has no answer: the top score should be clearly lower than when it has one.</summary>
/// <param name="LowLimit">Nine out of ten right answers score higher than this.</param>
/// <param name="ClearlyLow">Questions without an answer whose top score is below the limit.</param>
/// <param name="Separation">How often a question with an answer scores higher than one without.</param>
/// <param name="PickedByAi">Questions without an answer where Claude pointed at a file anyway.</param>
internal sealed record NoAnswerReport(
    int Questions,
    int WithoutHits,
    double MedianTopScore,
    double MedianTopScoreWithAnswer,
    double LowLimit,
    int ClearlyLow,
    double Separation,
    int PickedByAi)
{
    public static NoAnswerReport? Of(IReadOnlyCollection<QuestionResult> results)
    {
        var without = results.Where(result => !result.Question.HasAnswer).ToList();
        if (without.Count == 0)
        {
            return null;
        }

        var with = results.Where(result => result.Question.HasAnswer).ToList();
        List<double> answered = [.. with.Select(result => result.TopScore)];
        List<double> right = [.. with.Where(result => Scoring.HitAt(result.Question, result.Ranked, 1) == Scoring.Right).Select(result => result.TopScore)];
        List<double> unanswered = [.. without.Select(result => result.TopScore)];
        var limit = Statistics.Percentile(right, 0.1);
        return new(
            without.Count,
            without.Count(result => result.Ranked.Count == 0),
            Statistics.Percentile(unanswered, 0.5),
            Statistics.Percentile(answered, 0.5),
            limit,
            unanswered.Count(score => score < limit),
            Statistics.Separation(answered, unanswered),
            without.Count(result => result.PickedByAi));
    }
}
