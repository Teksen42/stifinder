namespace Stifinder.Cli.Measuring;

/// <summary>
/// How a list of hits is graded. A right file is worth 1 and a second best is worth a half.
/// hit@k is the most valuable file among the first k. The reciprocal rank is the best of value divided by place.
/// </summary>
internal static class Scoring
{
    public const double Right = 1;
    public const double SecondBest = 0.5;

    public static double Value(EvalQuestion question, string? file) =>
        file is null ? 0
        : question.Expected.Contains(file) ? Right
        : question.Acceptable.Contains(file) ? SecondBest
        : 0;

    /// <summary>A question may have only second bests, and then they are the best there is.</summary>
    public static double BestPossible(EvalQuestion question) => question.Expected.Count > 0 ? Right : SecondBest;

    /// <param name="ranked">File ids, the best first. Null is a hit that is not one of the files, such as a folder.</param>
    public static double HitAt(EvalQuestion question, IReadOnlyList<string?> ranked, int k) =>
        ranked.Take(k).Select(file => Value(question, file)).DefaultIfEmpty().Max();

    public static double ReciprocalRank(EvalQuestion question, IReadOnlyList<string?> ranked) =>
        ranked.Select((file, i) => Value(question, file) / (i + 1)).DefaultIfEmpty().Max();
}

internal readonly record struct QuestionScore(double HitAt1, double HitAt3, double HitAt10, double ReciprocalRank)
{
    public static QuestionScore Of(EvalQuestion question, IReadOnlyList<string?> ranked) => new(
        Scoring.HitAt(question, ranked, 1),
        Scoring.HitAt(question, ranked, 3),
        Scoring.HitAt(question, ranked, 10),
        Scoring.ReciprocalRank(question, ranked));

    public static QuestionScore operator -(QuestionScore one, QuestionScore other) => new(
        one.HitAt1 - other.HitAt1,
        one.HitAt3 - other.HitAt3,
        one.HitAt10 - other.HitAt10,
        one.ReciprocalRank - other.ReciprocalRank);
}

/// <summary>The mean over some questions, or over the differences between two ways of searching.</summary>
internal sealed record Metrics(int Questions, Estimate HitAt1, Estimate HitAt3, Estimate HitAt10, Estimate Mrr)
{
    public static Metrics Of(IReadOnlyCollection<QuestionScore> scores) => new(
        scores.Count,
        Bootstrap.Mean([.. scores.Select(score => score.HitAt1)]),
        Bootstrap.Mean([.. scores.Select(score => score.HitAt3)]),
        Bootstrap.Mean([.. scores.Select(score => score.HitAt10)]),
        Bootstrap.Mean([.. scores.Select(score => score.ReciprocalRank)]));
}
