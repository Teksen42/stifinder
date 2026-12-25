using Stifinder.Cli.Measuring;

namespace Stifinder.Cli.Tests;

/// <summary>The numbers here are worked out by hand.</summary>
public sealed class ScoringTests
{
    private static EvalQuestion Question(string[] expected, string[]? acceptable = null) =>
        new("q", "p", "?", expected, acceptable ?? [], "k", "let", null, "offentlig");

    [Fact]
    public void A_second_best_is_counted_by_itself_and_never_as_right()
    {
        var question = Question(["c"], ["b"]);
        string?[] ranked = ["b", null, "c"];

        Assert.Equal(new QuestionScore(HitAt1: 0, HitAt3: 1, HitAt10: 1, ReciprocalRank: 1.0 / 3, SecondBestFirst: 1), QuestionScore.Of(question, ranked));
        Assert.Equal(0, QuestionScore.Of(question, ["c", "b"]).SecondBestFirst); // the right one came first
        Assert.Equal(default, QuestionScore.Of(Question([], ["b"]), ["x", "b"])); // not even when it is all there is
    }

    [Fact]
    public void Four_questions_give_the_numbers_worked_out_by_hand()
    {
        QuestionResult[] results =
        [
            Result(Question(["a"]), ["a", "b"]),             // 1  1  1  1
            Result(Question(["c"], ["b"]), ["b", "x", "c"]), // 0  1  1  1/3, and the second best was first
            Result(Question(["d"]), ["x", "y", "z", "d"]),   // 0  0  1  1/4
            Result(Question(["e"]), []),                     // 0  0  0  0
        ];

        var metrics = Metrics.Of([.. results.Select(result => QuestionScore.Of(result.Question, result.Ranked))]);

        Assert.Equal(4, metrics.Questions);
        Assert.Equal(1.0 / 4, metrics.HitAt1.Value, 10);
        Assert.Equal(2.0 / 4, metrics.HitAt3.Value, 10);
        Assert.Equal(3.0 / 4, metrics.HitAt10.Value, 10);
        Assert.Equal(19.0 / 48, metrics.Mrr.Value, 10); // (1 + 1/3 + 1/4 + 0) / 4
        Assert.Equal(1.0 / 4, metrics.SecondBestFirst.Value, 10);
    }

    [Fact]
    public void Rank_10_counts_for_hit_at_10_and_rank_11_does_not()
    {
        var question = Question(["a"]);

        Assert.Equal(1, QuestionScore.Of(question, [.. Enumerable.Repeat("x", 9), "a"]).HitAt10);
        Assert.Equal(0, QuestionScore.Of(question, [.. Enumerable.Repeat("x", 10), "a"]).HitAt10);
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
    public void The_search_says_itself_when_nothing_fits()
    {
        // The score decides nothing: 0.05 is an answer, and one of the right ones was shown as unsure.
        var right = Enumerable.Range(1, 10).Select(i => Result(Question(["a"]), ["a"], score: i / 10.0) with { NothingFits = i == 9 });
        QuestionResult[] none =
        [
            Result(Question([]), ["x"], score: 0.05),
            Result(Question([]), [], score: 0) with { NothingFits = true },
            Result(Question([]), ["x"], score: 0.7) with { NothingFits = true },
        ];

        var report = NoAnswerReport.Of([.. right, .. none])!;

        Assert.Equal(3, report.Questions);
        Assert.Equal(1, report.WithoutHits);
        Assert.Equal(1, report.ShownAsSure);
        Assert.Equal(10, report.RightFirst);
        Assert.Equal(1, report.RightButUnsure);
        Assert.Equal(0.05, report.MedianTopScore, 10);
        Assert.Equal(0.55, report.MedianTopScoreWithAnswer, 10);
        Assert.Equal((10 + 10 + 3.5) / 30, report.Separation, 10); // 0.7 is beaten by 0.8, 0.9 and 1.0, and a tie counts a half
    }

    [Fact]
    public void Claude_says_itself_whether_it_is_sure()
    {
        var right = Result(Question(["a"]), ["a"], score: 0.5);
        var pointed = Result(Question([]), ["x"], score: 0.01) with { UsedAi = true, AiPointed = true };
        var pointedAnyway = pointed with { NothingFits = true }; // Claude may know better
        var didNot = Result(Question([]), ["x"], score: 0.99) with { UsedAi = true };

        Assert.Equal(1, NoAnswerReport.Of([right, pointed])!.ShownAsSure);
        Assert.Equal(1, NoAnswerReport.Of([right, pointedAnyway])!.ShownAsSure);
        Assert.Equal(0, NoAnswerReport.Of([right, didNot])!.ShownAsSure);
    }

    private static QuestionResult Result(EvalQuestion question, string?[] ranked, double score = 1) =>
        new(question, ranked, ranked.Length > 0 ? ranked[0] : null, FirstIsFolder: false, score, TimeSpan.FromMilliseconds(1), UsedAi: false, Notice: null, AiPointed: false, NothingFits: false);
}
