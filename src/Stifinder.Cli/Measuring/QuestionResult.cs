namespace Stifinder.Cli.Measuring;

/// <summary>What the search answered to one question.</summary>
/// <param name="Ranked">Ids from the set, the best first. Null is something the set does not have.</param>
/// <param name="First">The name of the first hit, or null when there is none.</param>
/// <param name="TopScore">The score of the first hit, or 0 when there is none.</param>
/// <param name="AiPointed">True when Claude pointed at one file as the answer.</param>
/// <param name="NothingFits">True when the search itself said that nothing fits well.</param>
internal sealed record QuestionResult(
    EvalQuestion Question,
    IReadOnlyList<string?> Ranked,
    string? First,
    bool FirstIsFolder,
    double TopScore,
    TimeSpan Time,
    bool UsedAi,
    string? Notice,
    bool AiPointed,
    bool NothingFits)
{
    /// <summary>
    /// Whether the first file was shown as the answer. Claude points at a file when it has found it, and the local search
    /// says when nothing fits. No limit is set here, so the number is about what the user sees.
    /// </summary>
    public bool IsSure => UsedAi ? AiPointed : Ranked.Count > 0 && !NothingFits;
}

/// <summary>Questions where nothing fits. It is a mistake to show a file as a sure answer to one of them.</summary>
/// <param name="RightFirst">Questions with an answer where a right file came first.</param>
/// <param name="RightButUnsure">How many of those were shown as unsure. Always saying "nothing fits" would do well on the others.</param>
/// <param name="Separation">How often a question with an answer scores higher than one without.</param>
internal sealed record NoAnswerReport(
    int Questions,
    int ShownAsSure,
    int WithoutHits,
    double MedianTopScore,
    double MedianTopScoreWithAnswer,
    int RightFirst,
    int RightButUnsure,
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
        var right = with.Where(result => QuestionScore.PlaceOf(result.Question, result.Ranked) == 1).ToList();
        List<double> unanswered = [.. without.Select(result => result.TopScore)];
        return new(
            without.Count,
            without.Count(result => result.IsSure),
            without.Count(result => result.Ranked.Count == 0),
            Statistics.Percentile(unanswered, 0.5),
            Statistics.Percentile(answered, 0.5),
            right.Count,
            right.Count(result => !result.IsSure),
            Statistics.Separation(answered, unanswered));
    }
}
