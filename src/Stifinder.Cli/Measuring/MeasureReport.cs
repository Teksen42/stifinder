namespace Stifinder.Cli.Measuring;

internal sealed record GroupMetrics(string Name, Metrics Metrics);

/// <param name="MostFiles">Files in the largest world. The times say nothing about a computer with far more.</param>
internal sealed record TimeReport(double MedianMs, double Percentile95Ms, double SlowestMs, int FewestFiles, int MostFiles);

/// <summary>A question where a right file was not first, or one without an answer that got one.</summary>
/// <param name="Place">Where the first right file came, or null when it was not among the first <see cref="Measurement.Depth"/>.</param>
/// <param name="First">What stood first instead.</param>
/// <param name="Question">Null for the locked questions, which nobody should look at.</param>
internal sealed record Miss(string Id, string Category, string Difficulty, bool HasAnswer, int? Place, string? Question, IReadOnlyList<string>? Right, string? First);

/// <param name="Excerpts">True when Claude was sent excerpts of the text.</param>
/// <param name="QuestionsAnswered">Questions where Claude took part. The rest are the local search alone.</param>
internal sealed record AiReport(
    string Model,
    bool Excerpts,
    int Questions,
    int QuestionsAnswered,
    int Calls,
    int FailedCalls,
    IReadOnlyDictionary<string, int> Notices,
    AssistantUsage? Usage);

internal sealed record MeasureReport(
    string Split,
    DateTimeOffset Today,
    int People,
    int Questions,
    Metrics Search,
    Metrics Baseline,
    Metrics BaselineWithoutSmallWords,
    Metrics Gain,
    IReadOnlyList<GroupMetrics> Categories,
    IReadOnlyList<GroupMetrics> Difficulties,
    TimeReport Time,
    NoAnswerReport? NoAnswer,
    int FoldersFirst,
    AiReport? Ai,
    IReadOnlyList<Miss> Misses)
{
    public static MeasureReport Of(MeasureRun run, EvalSet set, string split, AiReport? ai)
    {
        var answerable = run.Results.Where(result => result.Question.HasAnswer).ToList();
        var scores = answerable.Select(result => QuestionScore.Of(result.Question, result.Ranked)).ToList();
        var noAnswer = NoAnswerReport.Of(run.Results);
        List<double> times = [.. run.Results.Select(result => result.Time.TotalMilliseconds)];
        return new(
            split,
            MeasureClock.Today,
            run.Results.Select(result => result.Question.Person).Distinct().Count(),
            run.Results.Count,
            Metrics.Of(scores),
            Metrics.Of(run.Baseline),
            Metrics.Of(run.BaselineWithoutSmallWords),
            Metrics.Of([.. scores.Zip(run.BaselineWithoutSmallWords, (score, baseline) => score - baseline)]),
            GroupBy(question => question.Category),
            GroupBy(question => question.Difficulty),
            new(Statistics.Percentile(times, 0.5), Statistics.Percentile(times, 0.95), times.DefaultIfEmpty().Max(), run.FewestFiles, run.MostFiles),
            noAnswer,
            answerable.Count(result => result.FirstIsFolder && QuestionScore.PlaceOf(result.Question, result.Ranked) != 1),
            ai,
            [
                .. run.Results
                    .Where(result => result.Question.HasAnswer
                        ? QuestionScore.PlaceOf(result.Question, result.Ranked) != 1
                        : result.IsSure(noAnswer!.LowLimit))
                    .Select(result => MissOf(result, set, showQuestion: split != EvalSet.LockedSplit))
                    .OrderByDescending(miss => miss.Place ?? int.MaxValue)
                    .ThenBy(miss => miss.Id, StringComparer.Ordinal),
            ]);

        List<GroupMetrics> GroupBy(Func<EvalQuestion, string> key) =>
        [
            .. answerable.Zip(scores)
                .GroupBy(pair => key(pair.First.Question), pair => pair.Second)
                .OrderBy(group => group.Key, StringComparer.Create(Danish.Culture, ignoreCase: true))
                .Select(group => new GroupMetrics(group.Key, Metrics.Of([.. group]))),
        ];
    }

    private static Miss MissOf(QuestionResult result, EvalSet set, bool showQuestion)
    {
        var question = result.Question;
        return new(
            question.Id,
            question.Category,
            question.Difficulty,
            question.HasAnswer,
            QuestionScore.PlaceOf(question, result.Ranked),
            showQuestion ? question.Question : null,
            showQuestion ? [.. set.Files.Where(file => file.Person == question.Person && question.Expected.Contains(file.Id)).Select(file => Path.GetFileName(file.Path))] : null,
            showQuestion ? result.First : null);
    }
}
