using Stifinder.Cli.Measuring;

namespace Stifinder.Cli.Tests;

/// <summary>The numbers here are worked out by hand.</summary>
public sealed class ScoringTests
{
    private static EvalQuestion Question(string[] expected, string[]? acceptable = null) =>
        new("q", "p", "?", expected, acceptable ?? [], "k", "let", null, "offentlig");

    [Fact]
    public void A_right_file_counts_1_and_a_second_best_counts_a_half()
    {
        var question = Question(["c"], ["b"]);
        string?[] ranked = ["b", null, "c"];

        Assert.Equal(0.5, Scoring.HitAt(question, ranked, 1));
        Assert.Equal(1.0, Scoring.HitAt(question, ranked, 3));
        Assert.Equal(0.5, Scoring.ReciprocalRank(question, ranked)); // the best of 0.5/1 and 1/3
    }

    [Fact]
    public void Four_questions_give_the_numbers_worked_out_by_hand()
    {
        QuestionResult[] results =
        [
            Result(Question(["a"]), ["a", "b"]),             // 1    1  1  1
            Result(Question(["c"], ["b"]), ["b", "x", "c"]), // 0.5  1  1  0.5
            Result(Question(["d"]), ["x", "y", "z", "d"]),   // 0    0  1  0.25
            Result(Question(["e"]), []),                     // 0    0  0  0
        ];

        var metrics = Metrics.Of([.. results.Select(result => QuestionScore.Of(result.Question, result.Ranked))]);

        Assert.Equal(4, metrics.Questions);
        Assert.Equal(1.5 / 4, metrics.HitAt1.Value, 10);
        Assert.Equal(2.0 / 4, metrics.HitAt3.Value, 10);
        Assert.Equal(3.0 / 4, metrics.HitAt10.Value, 10);
        Assert.Equal(1.75 / 4, metrics.Mrr.Value, 10);
    }

    [Fact]
    public void Rank_10_counts_for_hit_at_10_and_rank_11_does_not()
    {
        var question = Question(["a"]);

        Assert.Equal(1, Scoring.HitAt(question, [.. Enumerable.Repeat("x", 9), "a"], 10));
        Assert.Equal(0, Scoring.HitAt(question, [.. Enumerable.Repeat("x", 10), "a"], 10));
    }

    [Fact]
    public void The_interval_for_two_values_is_the_whole_way_from_0_to_1()
    {
        // Two draws from {0, 1} give the mean 0, 0.5 and 1 with probability 1/4, 1/2 and 1/4, so 2.5 % and 97.5 % are 0 and 1.
        var estimate = Bootstrap.Mean([0, 1]);

        Assert.Equal((0.5, 0.0, 1.0), (estimate.Value, estimate.Low, estimate.High));
    }

    [Fact]
    public void The_interval_is_as_wide_as_the_theory_says_and_the_same_every_time()
    {
        // 100 yes/no answers with half of each: the standard error is 0.05, so the interval is about 0.5 +/- 0.098.
        double[] values = [.. Enumerable.Range(0, 100).Select(i => i % 2.0)];

        var estimate = Bootstrap.Mean(values);

        Assert.InRange(estimate.Low, 0.38, 0.42);
        Assert.InRange(estimate.High, 0.58, 0.62);
        Assert.Equal(estimate, Bootstrap.Mean(values));
    }

    [Fact]
    public void Equal_values_have_no_uncertainty_and_no_values_have_no_mean()
    {
        Assert.Equal(new Estimate(1, 1, 1), Bootstrap.Mean([1, 1, 1]));
        Assert.Equal(new Estimate(0, 0, 0), Bootstrap.Mean([]));
    }

    [Fact]
    public void Percentiles_lie_on_the_line_between_the_values()
    {
        double[] values = [4, 1, 3, 2];

        Assert.Equal(2.5, Statistics.Percentile(values, 0.5), 10);
        Assert.Equal(3.85, Statistics.Percentile(values, 0.95), 10); // position 0.95 * 3 = 2.85
        Assert.Equal(7, Statistics.Percentile([7], 0.95), 10);
    }

    [Fact]
    public void Separation_is_the_share_of_pairs_in_the_right_order()
    {
        // 0.9 and 0.8 beat both, 0.3 beats only 0.1: five of six pairs.
        Assert.Equal(5.0 / 6, Statistics.Separation([0.9, 0.8, 0.3], [0.5, 0.1]), 10);
        Assert.Equal(0.5, Statistics.Separation([0.4], [0.4]), 10);
    }

    [Fact]
    public void Questions_without_an_answer_are_judged_on_the_top_score()
    {
        // Right answers score 1.0, 0.9 ... 0.1, so the 10th percentile is at position 0.9: 0.1 + 0.9 * 0.1 = 0.19.
        var right = Enumerable.Range(1, 10).Select(i => Result(Question(["a"]), ["a"], score: i / 10.0));
        QuestionResult[] none = [Result(Question([]), ["x"], score: 0.05), Result(Question([]), [], score: 0), Result(Question([]), ["x"], score: 0.7)];

        var report = NoAnswerReport.Of([.. right, .. none])!;

        Assert.Equal(3, report.Questions);
        Assert.Equal(1, report.WithoutHits);
        Assert.Equal(0.19, report.LowLimit, 10);
        Assert.Equal(2, report.ClearlyLow);
        Assert.Equal(0.05, report.MedianTopScore, 10);
        Assert.Equal(0.55, report.MedianTopScoreWithAnswer, 10);
        Assert.Equal((10 + 10 + 3.5) / 30, report.Separation, 10); // 0.7 is beaten by 0.8, 0.9 and 1.0, and a tie counts a half
    }

    private static QuestionResult Result(EvalQuestion question, string?[] ranked, double score = 1) =>
        new(question, ranked, [.. ranked.Select(id => id ?? "mappe")], score, TimeSpan.FromMilliseconds(1), false, null, false);
}
