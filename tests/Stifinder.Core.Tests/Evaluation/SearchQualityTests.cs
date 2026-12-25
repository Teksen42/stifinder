using System.Runtime.CompilerServices;
using Stifinder.Core.Evaluation;
using Stifinder.Core.Model;

namespace Stifinder.Core.Tests.Evaluation;

/// <summary>Runs the questions in evals through the real search.</summary>
public class SearchQualityTests
{
    private static readonly EvalSet Set = EvalSet.Load(Folder());

    private static string Folder([CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "..", "evals"));

    private static async Task<EvalReport> Measure(string part) => await Evaluator.RunAsync(
        "Stifinder", Set.CreateSearch(Set.CreateIndex(), new NoAssistant(), () => new()), Set.Part(part), cancellationToken: TestContext.Current.CancellationToken);

    [Fact]
    public void The_questions_are_sound()
    {
        Assert.InRange(Set.Files.Count, 400, 600);
        Assert.Equal(120, Set.Questions.Count);
        Assert.Equal(40, Set.Part(EvalSet.Test).Count);
        Assert.Equal(80, Set.Part(EvalSet.Development).Count);
        Assert.Equal(120, Set.Questions.Select(question => question.Question).Distinct(StringComparer.OrdinalIgnoreCase).Count());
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
    [InlineData(EvalSet.Development, 0.86, 0.95, 0.96, 0.91)]
    [InlineData(EvalSet.Test, 0.80, 0.82, 0.87, 0.82)]
    public async Task The_search_stays_as_good_as_it_is(string part, double first, double topThree, double topTen, double mrr)
    {
        var score = (await Measure(part)).Total;

        Assert.True(
            score.HitAt1 >= first && score.HitAt3 >= topThree && score.HitAt10 >= topTen && score.Mrr >= mrr,
            $"The search got worse on \"{part}\": {score}. Write evals/resultat.md again to see which questions.");
    }

    [Theory]
    [InlineData(EvalSet.Development)]
    [InlineData(EvalSet.Test)]
    public async Task The_search_is_far_better_than_file_names_alone(string part)
    {
        var names = await Evaluator.RunAsync(
            "Filnavne", new FileNameSearch(Set.CreateIndex(), withoutFiller: true), Set.Part(part), cancellationToken: TestContext.Current.CancellationToken);

        Assert.True((await Measure(part)).Total.HitAt1 >= names.Total.HitAt1 + 0.5);
    }

    /// <summary>
    /// Writes evals/resultat.md when STIFINDER_SKRIV_RESULTAT is 1. The test questions are for this and for the
    /// floors, never for tuning: once a change is made to get one of them right, they no longer measure anything.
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
                reports.Add(await Evaluator.RunAsync($"{title}, {name}", search, Set.Part(part), cancellationToken: TestContext.Current.CancellationToken));
            }
        }

        var text = EvalMarkdown.Write("Hvor god er søgningen?", reports, [.. reports.Where(report => report.Name.StartsWith("Stifinder", StringComparison.Ordinal))], Note);
        await File.WriteAllTextAsync(Path.Combine(Folder(), "resultat.md"), text, TestContext.Current.CancellationToken);
    }

    private const string Note = """
        Målt uden Claude på 500 opdigtede filer og mapper. Søgningen er rettet til efter de 80 spørgsmål i "udvikling". De 40 i "test" blev skrevet først, lagt til side og kørt, da søgningen var færdig.
        "Kun filnavne" kræver, at alle ord i spørgsmålet står i filnavnet, og viser den nyeste først. "Uden fyldord" hjælper den ved at fjerne ord som "find" og "min". Søgefeltet i Windows kan også finde tekst i filer, så det er ikke en måling af Windows.
        Filer, spørgsmål, ordliste og søgning er lavet af den samme (en AI), så testen er ikke blind, og tallene er sikkert højere, end de vil være på en rigtig computer. Ord, som nogle af testspørgsmålene hænger på, for eksempel "strøm" om en elregning, blev med vilje holdt ude af ordlisten. Det forklarer de fleste af fejlene i testen.
        """;
}

internal sealed class NoAssistant : IAssistant
{
    public bool IsReady => false;

    public Task<Interpretation> InterpretAsync(string question, DateOnly today, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<RankedAnswer> RankAsync(string question, IReadOnlyList<RankCandidate> candidates, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<TidySuggestion> SuggestTidyAsync(string folderName, IReadOnlyList<TidyFile> files, IReadOnlyList<string> existingFolders, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task TestAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
}
