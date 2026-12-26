using System.Runtime.CompilerServices;
using Stifinder.Core.Model;
using Stifinder.Core.Search;
using Stifinder.Core.Text;

namespace Stifinder.Core.Tests.Evaluation;

/// <summary>Runs the questions in evals through the real search.</summary>
public class SearchQualityTests
{
    private static readonly EvalSet Set = EvalSet.Load(Folder());

    private static string Folder([CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "..", "evals"));

    private static EvalReport Measure(string part) => Evaluator.Run(
        "Stifinder", Set.CreateSearch(Set.CreateIndex(), new NoAssistant(), () => new()), Set.Part(part), cancellationToken: TestContext.Current.CancellationToken);

    [Fact]
    public void The_questions_are_sound()
    {
        Assert.InRange(Set.Files.Count, 400, 600);
        Assert.Equal(180, Set.Questions.Count);
        Assert.Equal(40, Set.Part(EvalSet.Test).Count);
        Assert.Equal(140, Set.Part(EvalSet.Development).Count);
        Assert.Equal(180, Set.Questions.Select(question => question.Question).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        var paths = Set.Files.Select(file => file.Path).ToHashSet();
        Assert.All(Set.Questions, question => Assert.NotEmpty(question.Answers));
        Assert.All(Set.Questions.SelectMany(question => question.Answers), answer => Assert.Contains(answer, paths));
    }

    [Fact]
    public void Nothing_in_the_files_looks_like_a_cpr_number()
    {
        var index = Set.CreateIndex();
        Assert.All(Set.Files, file => Assert.DoesNotMatch(@"\d{6}[- ]?\d{4}(?!\d)", file.Name + " " + index.GetText(file.Id)));
    }

    [Theory]
    [InlineData("find min kontrakt fra novafikt", "Ansættelsesaftale underskrevet.pdf")]
    [InlineData("find medarbejderhåndbogen", "Employee_Handbook_DK_2026.pdf")]
    public void The_owners_own_examples_are_first(string question, string name)
    {
        var search = Set.CreateSearch(Set.CreateIndex(), new NoAssistant(), () => new());

        Assert.Equal(name, search.SearchLocal(question, 200, TestContext.Current.CancellationToken).Hits[0].Entry.Name);
    }

    /// <summary>A little below what was reached, so a change that makes the search worse is caught.</summary>
    [Theory]
    [InlineData(EvalSet.Development, 0.88, 0.96, 0.98, 0.92)]
    [InlineData(EvalSet.Test, 0.92, 0.95, 0.97, 0.94)]
    public void The_search_stays_as_good_as_it_is(string part, double first, double topThree, double topTen, double mrr)
    {
        var score = Measure(part).Total;

        Assert.True(
            score.HitAt1 >= first && score.HitAt3 >= topThree && score.HitAt10 >= topTen && score.Mrr >= mrr,
            $"The search got worse on \"{part}\": {score}. Write evals/resultat.md again to see which questions.");
    }

    /// <summary>
    /// "Nothing fits" must be true when it is said, or nobody will believe it, and it must be said when nothing does. The
    /// first matters most: the right file under that heading is worse than a wrong file without it.
    /// </summary>
    [Fact]
    public void The_search_knows_when_nothing_fits()
    {
        var (answerable, unanswerable) = SaidNothingFits();

        Assert.InRange(answerable, 0, Set.Questions.Count / 10);
        Assert.InRange(unanswerable, Set.Unanswerable.Count * 9 / 10, Set.Unanswerable.Count);
    }

    private static (int Answerable, int Unanswerable) SaidNothingFits()
    {
        var search = Set.CreateSearch(Set.CreateIndex(), new NoAssistant(), () => new());
        return (Count(Set.Questions.Select(question => question.Question)), Count(Set.Unanswerable));

        int Count(IEnumerable<string> questions) =>
            questions.Count(question => search.SearchLocal(question, 200, TestContext.Current.CancellationToken).NothingFits);
    }

    /// <summary>
    /// English questions to a computer with English and Danish files. A whole sentence has many words that say nothing, so
    /// it is counted by itself. A right file under "nothing fits" does not count, because then nobody believes it.
    /// </summary>
    [Theory]
    [InlineData("sætning", 0.68)]
    [InlineData("kort", 0.92)]
    public void English_questions_are_answered_too(string category, double least)
    {
        var set = EvalSet.Load(Path.Combine(Folder(), "engelsk"));
        var search = set.CreateSearch(set.CreateIndex(), new NoAssistant(), () => new());
        var questions = set.Questions.Where(question => question.Category == category).ToList();

        var right = questions.Count(question =>
            search.SearchLocal(question.Question, 200, TestContext.Current.CancellationToken) is { NothingFits: false } answer && question.Answers.Contains(answer.Hits[0].Entry.Path));

        Assert.True(right >= least * questions.Count, $"{right} of {questions.Count}");
    }

    [Fact]
    public void An_english_question_without_an_answer_gets_none()
    {
        var set = EvalSet.Load(Path.Combine(Folder(), "engelsk"));
        var search = set.CreateSearch(set.CreateIndex(), new NoAssistant(), () => new());

        Assert.InRange(set.Unanswerable.Count(question => search.SearchLocal(question, 200, TestContext.Current.CancellationToken).NothingFits), set.Unanswerable.Count * 9 / 10, set.Unanswerable.Count);
    }

    /// <summary>English rules are for English questions only, and none of the Danish ones may be taken for one.</summary>
    [Fact]
    public void The_language_of_a_question_is_seen()
    {
        var english = EvalSet.Load(Path.Combine(Folder(), "engelsk"));

        // A few of the questions about size and folders are in English.
        Assert.Equal(
            ["N04", "N07", "N12", "N18", "N25", "N26", "N35", "N48"],
            Set.Questions.Where(question => question.Category != "engelsk" && IsEnglish(question.Question)).Select(question => question.Id));
        Assert.All(english.Questions.Where(question => question.Category == "sætning"), question => Assert.True(IsEnglish(question.Question), question.Question));

        static bool IsEnglish(string question) => EnglishQuestion.IsEnglish(TextNormalizer.Words(question));
    }

    [Theory]
    [InlineData(EvalSet.Development)]
    [InlineData(EvalSet.Test)]
    public void The_search_is_far_better_than_file_names_alone(string part)
    {
        var names = Evaluator.Run(
            "Filnavne", new FileNameSearch(Set.CreateIndex(), withoutFiller: true), Set.Part(part), cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(Measure(part).Total.HitAt1 >= names.Total.HitAt1 + 0.5);
    }

    /// <summary>
    /// Writes evals/resultat.md when STIFINDER_SKRIV_RESULTAT is 1. Both parts have been tuned on, so the numbers are for
    /// catching a change that makes the search worse. How good it is on new questions is measured on evals/blind, by the
    /// command line and never by a test here.
    /// </summary>
    [Fact]
    public async Task Writes_the_result()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("STIFINDER_SKRIV_RESULTAT") == "1", "Kun når resultatet skal skrives.");
        var reports = new List<EvalReport>();
        foreach (var (part, name) in new[] { (EvalSet.Development, "udvikling"), (EvalSet.Test, "test") })
        {
            var index = Set.CreateIndex();
            foreach (var (search, title) in new (ISmartSearch, string)[]
            {
                (Set.CreateSearch(index, new NoAssistant(), () => new()), "Stifinder"),
                (new FileNameSearch(index, withoutFiller: true), "Kun filnavne, uden fyldord"),
                (new FileNameSearch(index), "Kun filnavne"),
            })
            {
                reports.Add(Evaluator.Run($"{title}, {name}", search, Set.Part(part), cancellationToken: TestContext.Current.CancellationToken));
            }
        }

        var text = EvalMarkdown.Write("Hvor god er søgningen?", reports, [.. reports.Where(report => report.Name.StartsWith("Stifinder", StringComparison.Ordinal))], Note());
        await File.WriteAllTextAsync(Path.Combine(Folder(), "resultat.md"), text, TestContext.Current.CancellationToken);
    }

    private static string Note()
    {
        var (answerable, unanswerable) = SaidNothingFits();
        return $"""
        **Begge dele, "udvikling" og "test", er nu brugt til at rette søgningen til efter.** Tallene siger derfor kun, om en ændring gør søgningen dårligere, og ikke hvor god den er. Det ærlige tal kommer fra evals/blind, som den, der retter søgningen, ikke har set.
        Målt uden Claude på 500 opdigtede filer og mapper. De 40 spørgsmål i "test" var holdt for sig selv, indtil den første søgning var færdig. Dengang var den rigtige fil nummer 1 i 85 % af dem. Det er det sidste ærlige tal herfra. Siden er hverdagsord som "strøm" om en elregning kommet med i ordlisten, og det er en stor del af fremgangen.
        60 af spørgsmålene i "udvikling" kom til senere. De handler om størrelse, mapper, steder, tid og andre ord, for dem klarede søgningen dårligst. De er taget med faste spring fra en bunke på 262, som søgningen er rettet til efter, så også dem, den ikke kan, er med.
        Søgningen siger også, når intet passer godt. Det siger den ved {unanswerable} af {Set.Unanswerable.Count} spørgsmål, som ingen af filerne svarer på, og fejlagtigt ved {answerable} af de {Set.Questions.Count}, der har et svar. Grænsen er sat efter de samme spørgsmål, og på en rigtig computer med mange flere filer er der flere tilfældige træf, så dér vil den oftere tage fejl.
        "Kun filnavne" kræver, at alle ord i spørgsmålet står i filnavnet, og viser den nyeste først. "Uden fyldord" hjælper den ved at fjerne ord som "find" og "min". Søgefeltet i Windows kan også finde tekst i filer, så det er ikke en måling af Windows.
        Filer, spørgsmål, ordliste og søgning er lavet af den samme (en AI), og tallene er sikkert højere, end de vil være på en rigtig computer.
        """;
    }
}

internal sealed class NoAssistant : IAssistant
{
    public bool IsReady => false;

    public Task<Interpretation> InterpretAsync(string question, DateOnly today, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<RankedAnswer> RankAsync(string question, IReadOnlyList<RankCandidate> candidates, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<TidySuggestion> SuggestTidyAsync(string folderName, IReadOnlyList<TidyFile> files, IReadOnlyList<string> existingFolders, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task TestAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
}
