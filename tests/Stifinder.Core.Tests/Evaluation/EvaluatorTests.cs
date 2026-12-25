using Stifinder.Core.Evaluation;
using Stifinder.Core.Model;

namespace Stifinder.Core.Tests.Evaluation;

public class EvaluatorTests
{
    private static readonly FileEntry[] Files = [.. Enumerable.Range(0, 20).Select(i => new FileEntry(
        i, $@"C:\x\{i}.txt", $"{i}.txt", @"C:\x", "txt", FileKind.Text, 1, DateTime.UnixEpoch, DateTime.UnixEpoch, ContentState.NotApplicable))];

    private static readonly EvalQuestion[] Questions =
    [
        new("1", "udvikling", "let", "first", [@"C:\x\0.txt"]),
        new("2", "udvikling", "let", "second", [@"C:\x\9.txt", @"C:\X\1.TXT"]),
        new("3", "udvikling", "svær", "fifth", [@"C:\x\4.txt"]),
        new("4", "udvikling", "svær", "never", [@"C:\x\nowhere.txt"]),
    ];

    [Fact]
    public async Task Counts_how_often_the_right_file_is_near_the_top()
    {
        var report = await Evaluator.RunAsync("Prøve", new InOrder(), Questions, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(new EvalScore(4, 0.25, 0.5, 0.75, (1 + 0.5 + 0.2 + 0) / 4), report.Total);
        Assert.Equal(["let", "svær"], report.ByCategory.Keys);
        Assert.Equal(new EvalScore(2, 0.5, 1, 1, 0.75), report.ByCategory["let"]);
    }

    [Fact]
    public async Task Misses_are_the_questions_where_the_right_file_is_not_first()
    {
        var report = await Evaluator.RunAsync("Prøve", new InOrder(), Questions, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal([("2", 2), ("3", 5), ("4", (int?)null)], report.Misses.Select(miss => (miss.Question.Id, miss.Rank)));
        Assert.Equal(["0.txt", "1.txt", "2.txt"], report.Misses[0].Top);
    }

    [Fact]
    public async Task Can_ask_the_full_search_as_well()
    {
        var search = new InOrder();
        await Evaluator.RunAsync("Prøve", search, Questions, useAssistant: true, TestContext.Current.CancellationToken);

        Assert.Equal(4, search.Asked);
    }

    [Fact]
    public async Task Report_is_written_as_markdown()
    {
        var report = await Evaluator.RunAsync("Prøve", new InOrder(), Questions, cancellationToken: TestContext.Current.CancellationToken);

        var text = EvalMarkdown.Write("Måling", [report], [report], "Første.\nAnden.");

        Assert.Contains("\n\nFørste.\n\nAnden.\n\n## ", text, StringComparison.Ordinal);

        Assert.Contains("| Prøve | 4 | 25 % | 50 % | 75 % | 0,43 |", text, StringComparison.Ordinal);
        Assert.Contains("| svær | 2 | 0 % | 0 % | 50 % | 0,10 |", text, StringComparison.Ordinal);
        Assert.Contains("| 3 | fifth | 5 | 0.txt |", text, StringComparison.Ordinal);
        Assert.Contains("| 4 | never | ikke fundet | 0.txt |", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Baseline_wants_every_word_in_the_file_name()
    {
        FileEntry Named(int id, string name, int day) => Files[0] with { Id = id, Name = name, Path = @"C:\x\" + name, ModifiedUtc = DateTime.UnixEpoch.AddDays(day) };
        var index = new InMemoryFileIndex([Named(1, "Kontrakt gammel.pdf", 1), Named(2, "KONTRAKT ny.pdf", 2), Named(3, "Aftale.pdf", 3)]);
        var token = TestContext.Current.CancellationToken;

        Assert.Equal([2L, 1L], new FileNameSearch(index).SearchLocal("kontrakt", cancellationToken: token).Hits.Select(hit => hit.Entry.Id));
        Assert.Empty(new FileNameSearch(index).SearchLocal("find min kontrakt", cancellationToken: token).Hits);
        Assert.Equal(2, new FileNameSearch(index, withoutFiller: true).SearchLocal("find min kontrakt", cancellationToken: token).Hits.Count);
    }

    /// <summary>Gives the same files in the same order whatever is asked.</summary>
    private sealed class InOrder : ISmartSearch
    {
        public int Asked { get; private set; }

        public SearchResult SearchLocal(string question, int limit = 200, CancellationToken cancellationToken = default) =>
            new(SearchQuery.Empty, [.. Files.Take(limit).Select(file => new SearchHit(file, 1, [], null, [], ""))], Files.Length, TimeSpan.Zero);

        public Task<SmartAnswer> AskAsync(string question, CancellationToken cancellationToken = default)
        {
            Asked++;
            return Task.FromResult(new SmartAnswer(SearchLocal(question, 200, cancellationToken), true, null, null, null));
        }
    }
}
