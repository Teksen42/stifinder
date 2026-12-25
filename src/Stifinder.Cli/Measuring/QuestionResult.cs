namespace Stifinder.Cli.Measuring;

/// <summary>What the search answered to one question.</summary>
/// <param name="Ranked">Ids from the set, the best first. Null is something the set does not have.</param>
/// <param name="First">The name of the first hit, or null when there is none.</param>
/// <param name="TopScore">The score of the first hit, or 0 when there is none.</param>
/// <param name="AiPointed">True when Claude pointed at one file as the answer.</param>
internal sealed record QuestionResult(
    EvalQuestion Question,
    IReadOnlyList<string?> Ranked,
    string? First,
    bool FirstIsFolder,
    double TopScore,
    TimeSpan Time,
    bool UsedAi,
    string? Notice,
    bool AiPointed)
{
    /// <summary>
    /// Claude says itself when it has found the file. The local search never says how sure it is, so there a file
    /// counts as a sure answer when it scores as high as the right answers do.
    /// </summary>
    /// <param name="lowLimit">See <see cref="NoAnswerReport.LowLimit"/>.</param>
    public bool IsSure(double lowLimit) => UsedAi ? AiPointed : Ranked.Count > 0 && TopScore >= lowLimit;
}

/// <summary>Questions where nothing fits. It is a mistake to show a file as a sure answer to one of them.</summary>
/// <param name="LowLimit">Nine out of ten right answers score higher than this.</param>
/// <param name="Separation">How often a question with an answer scores higher than one without.</param>
internal sealed record NoAnswerReport(
    int Questions,
    int ShownAsSure,
    int WithoutHits,
    double MedianTopScore,
    double MedianTopScoreWithAnswer,
    double LowLimit,
    double Separation)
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
        List<double> right = [.. with.Where(result => QuestionScore.PlaceOf(result.Question, result.Ranked) == 1).Select(result => result.TopScore)];
        List<double> unanswered = [.. without.Select(result => result.TopScore)];
        var limit = Statistics.Percentile(right, 0.1);
        return new(
            without.Count,
            without.Count(result => result.IsSure(limit)),
            without.Count(result => result.Ranked.Count == 0),
            Statistics.Percentile(unanswered, 0.5),
            Statistics.Percentile(answered, 0.5),
            limit,
            Statistics.Separation(answered, unanswered));
    }
}
