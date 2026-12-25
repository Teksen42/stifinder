namespace Stifinder.Cli.Measuring;

/// <summary>
/// How a list of hits is graded, after the rules in evals/blind/README.md: one of the expected files is enough, and
/// a second best is never right. It is counted by itself, when it is what the user sees first.
/// </summary>
/// <param name="HitAt1">1 when the first hit is right, or else 0.</param>
/// <param name="ReciprocalRank">1 divided by the place of the first right file, and 0 when there is none.</param>
internal readonly record struct QuestionScore(double HitAt1, double HitAt3, double HitAt10, double ReciprocalRank, double SecondBestFirst)
{
    /// <param name="ranked">Ids from the set, the best first. Null is something the set does not have.</param>
    public static QuestionScore Of(EvalQuestion question, IReadOnlyList<string?> ranked)
    {
        var place = PlaceOf(question, ranked);
        return new(
            place <= 1 ? 1 : 0,
            place <= 3 ? 1 : 0,
            place <= 10 ? 1 : 0,
            place is { } found ? 1.0 / found : 0,
            ranked is [{ } first, ..] && question.Acceptable.Contains(first) ? 1 : 0);
    }

    /// <summary>The place of the first right file, counted from 1, or null.</summary>
    public static int? PlaceOf(EvalQuestion question, IReadOnlyList<string?> ranked)
    {
        for (var i = 0; i < ranked.Count; i++)
        {
            if (ranked[i] is { } id && question.Expected.Contains(id))
            {
                return i + 1;
            }
        }

        return null;
    }

    public static QuestionScore operator -(QuestionScore one, QuestionScore other) => new(
        one.HitAt1 - other.HitAt1,
        one.HitAt3 - other.HitAt3,
        one.HitAt10 - other.HitAt10,
        one.ReciprocalRank - other.ReciprocalRank,
        one.SecondBestFirst - other.SecondBestFirst);
}

/// <summary>The mean over some questions, or over the differences between two ways of searching.</summary>
internal sealed record Metrics(int Questions, Estimate HitAt1, Estimate HitAt3, Estimate HitAt10, Estimate Mrr, Estimate SecondBestFirst)
{
    public static Metrics Of(IReadOnlyCollection<QuestionScore> scores) => new(
        scores.Count,
        Bootstrap.Mean([.. scores.Select(score => score.HitAt1)]),
        Bootstrap.Mean([.. scores.Select(score => score.HitAt3)]),
        Bootstrap.Mean([.. scores.Select(score => score.HitAt10)]),
        Bootstrap.Mean([.. scores.Select(score => score.ReciprocalRank)]),
        Bootstrap.Mean([.. scores.Select(score => score.SecondBestFirst)]));
}
