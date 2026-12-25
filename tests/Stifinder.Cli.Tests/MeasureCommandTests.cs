using System.Text.Json;
using Stifinder.Core.Model;
using Stifinder.Core.Tests;

namespace Stifinder.Cli.Tests;

public sealed class MeasureCommandTests : IDisposable
{
    private const string Files = """
        [
          { "id": "f1", "person": "mette", "path": "C:\\Users\\mette\\Dokumenter\\kontrakt.pdf", "size": 10, "modified": "2026-03-01T10:00:00", "created": "2026-03-01T10:00:00", "text": "noget" },
          { "id": "f2", "person": "mette", "path": "C:\\Users\\mette\\Hentet\\budget.xlsx", "size": 10, "modified": "2026-03-01T10:00:00", "created": "2026-03-01T10:00:00", "text": null },
          { "id": "f1", "person": "ali", "path": "C:\\Users\\ali\\Skrivebord\\kontrakt.pdf", "size": 10, "modified": "2026-03-01T10:00:00", "created": "2026-03-01T10:00:00", "text": null }
        ]
        """;

    private const string Questions = """
        [
          { "id": "q1", "person": "mette", "question": "kontrakt", "expected": ["f1"], "acceptable": [], "category": "navn", "difficulty": "let", "why": "", "split": "offentlig" },
          { "id": "q2", "person": "mette", "question": "mit | budget", "expected": ["f2"], "acceptable": ["f1"], "category": "indhold", "difficulty": 2, "why": "", "split": "offentlig" },
          { "id": "q3", "person": "ali", "question": "kontrakt", "expected": ["f1"], "acceptable": [], "category": "navn", "difficulty": "let", "why": "", "split": "offentlig" },
          { "id": "q4", "person": "ali", "question": "enhjørning", "expected": [], "acceptable": [], "category": "intet svar", "difficulty": "let", "why": "", "split": "offentlig" },
          { "id": "q5", "person": "ali", "question": "hemmeligt spørgsmål", "expected": ["f1"], "acceptable": [], "category": "navn", "difficulty": "let", "why": "", "split": "laast" }
        ]
        """;

    private readonly TempFolder _temp = new();
    private readonly FakeServices _services;
    private readonly string[] _set;

    public MeasureCommandTests()
    {
        _services = new FakeServices(_temp.Combine("data"));
        _set = ["maal", "--filer", _temp.Write("filer.json", Files), "--spoergsmaal", _temp.Write("spoergsmaal.json", Questions)];

        // Always puts the contract first, so q1 and q3 are right, and q2 gets the second best before the right one.
        _services.Answer = (question, index) => question is "enhjørning" or "hemmeligt spørgsmål"
            ? []
            : [.. index.Snapshot().Where(entry => !entry.IsFolder).OrderByDescending(entry => entry.Name).Select((entry, i) => FakeServices.Hit(entry, 1.0 / (i + 1)))];
    }

    public void Dispose() => _temp.Dispose();

    [Fact]
    public async Task The_numbers_are_the_ones_worked_out_by_hand()
    {
        var json = await JsonAsync();

        // hit@1: 1, 0, 1. hit@3: 1, 1, 1. Reciprocal rank: 1, 1/2, 1. In q2 the second best is first.
        Assert.Equal(3, Number(json, "search", "questions"));
        Assert.Equal(2.0 / 3, Number(json, "search", "hitAt1", "value"), 10);
        Assert.Equal(1.0 / 3, Number(json, "search", "secondBestFirst", "value"), 10);
        Assert.Equal(1, Number(json, "search", "hitAt3", "value"), 10);
        Assert.Equal(2.5 / 3, Number(json, "search", "mrr", "value"), 10);

        // The file name alone finds the two contracts, but "mit" and "|" are not in the name of the budget.
        Assert.Equal(2.0 / 3, Number(json, "baseline", "hitAt1", "value"), 10);
        Assert.Equal(1, Number(json, "baselineWithoutSmallWords", "hitAt1", "value"), 10);

        // The gain is measured against the stronger of the two, which wins here: 2/3 - 3/3.
        Assert.Equal(-1.0 / 3, Number(json, "gain", "hitAt1", "value"), 10);
    }

    [Fact]
    public async Task There_is_a_line_for_each_category_and_difficulty()
    {
        var json = await JsonAsync();

        Assert.Equal(["indhold", "navn"], json.GetProperty("categories").EnumerateArray().Select(group => group.GetProperty("name").GetString()));
        Assert.Equal(["2", "let"], json.GetProperty("difficulties").EnumerateArray().Select(group => group.GetProperty("name").GetString()));
        Assert.Equal(0, Number(json.GetProperty("categories")[0], "metrics", "hitAt1", "value"));
        Assert.Equal(1, Number(json.GetProperty("categories")[1], "metrics", "hitAt1", "value"));
    }

    [Fact]
    public async Task Each_person_is_searched_alone_on_christmas_day()
    {
        await JsonAsync();

        Assert.Equal(2, _services.Searched.Count);
        Assert.Equal([1, 2], _services.Searched.Select(index => index.Snapshot().Count(entry => !entry.IsFolder)).Order());
        Assert.Equal(CliRun.Now, _services.SearchClock!.GetUtcNow());
        Assert.Equal(12, _services.SearchClock.GetLocalNow().Hour);
    }

    [Fact]
    public async Task Misses_and_questions_without_an_answer_are_listed()
    {
        var json = await JsonAsync();

        var miss = Assert.Single(json.GetProperty("misses").EnumerateArray().ToList());
        Assert.Equal("q2", miss.GetProperty("id").GetString());
        Assert.Equal(2, miss.GetProperty("place").GetInt32());
        Assert.Equal("kontrakt.pdf", miss.GetProperty("first").GetString());
        Assert.Equal(1, Number(json, "noAnswer", "questions"));
        Assert.Equal(1, Number(json, "noAnswer", "withoutHits"));
    }

    [Fact]
    public async Task A_folder_can_be_the_right_answer()
    {
        _temp.Write("filer.json", Files.Replace("[\n", """
            [
              { "id": "d1", "person": "mette", "path": "C:\\Users\\mette\\Dokumenter\\bolig", "kind": "Folder", "size": 0, "modified": "2026-03-01T09:00:00Z", "created": "2026-03-01T09:00:00Z", "text": null },
            """, StringComparison.Ordinal));
        _temp.Write("spoergsmaal.json", Questions.Replace("\"expected\": [\"f2\"]", "\"expected\": [\"d1\"]", StringComparison.Ordinal));
        _services.Answer = (question, index) => question == "enhjørning"
            ? []
            : [.. index.Snapshot().OrderByDescending(entry => entry.Name == "bolig").Select(entry => FakeServices.Hit(entry))];

        var json = await JsonAsync();

        Assert.Equal(1, Number(json.GetProperty("categories")[0], "metrics", "hitAt1", "value"));
        Assert.Equal(1, Number(json, "foldersFirst")); // q1 wanted a file, and in q2 the folder was right
        Assert.Equal(2, Number(json, "time", "mostFiles")); // the folder is not a file
    }

    [Fact]
    public async Task A_file_shown_as_a_sure_answer_to_nothing_is_a_mistake()
    {
        _services.Answer = (_, index) => [.. index.Snapshot().Where(entry => !entry.IsFolder).Select(entry => FakeServices.Hit(entry))];

        var json = await JsonAsync();
        var report = await CliRun.Of(_services, _set);

        Assert.Equal(1, Number(json, "noAnswer", "shownAsSure"));
        Assert.Contains("q4", json.GetProperty("misses").EnumerateArray().Select(miss => miss.GetProperty("id").GetString()));
        Assert.Contains("0 af 1 er klaret rigtigt", report.Out, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_file_the_search_doubts_is_not_a_sure_answer()
    {
        _services.Answer = (_, index) => [.. index.Snapshot().Where(entry => !entry.IsFolder).Select(entry => FakeServices.Hit(entry) with { Fit = SearchResult.LowestFit / 2 })];

        var json = await JsonAsync();
        var report = await CliRun.Of(_services, _set);

        Assert.Equal(0, Number(json, "noAnswer", "shownAsSure"));
        Assert.Equal(Number(json, "noAnswer", "rightFirst"), Number(json, "noAnswer", "rightButUnsure"));
        Assert.DoesNotContain("q4", json.GetProperty("misses").EnumerateArray().Select(miss => miss.GetProperty("id").GetString()));
        Assert.Contains("1 af 1 er klaret rigtigt", report.Out, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_unknown_kind_stops_the_measuring()
    {
        _temp.Write("filer.json", Files.Replace("\"size\": 10", "\"kind\": \"Mappe\", \"size\": 10", StringComparison.Ordinal));

        Assert.Equal(1, (await CliRun.Of(_services, _set)).Code);
    }

    [Fact]
    public async Task The_locked_questions_are_only_run_on_request_and_never_shown()
    {
        var open = await CliRun.Of(_services, _set);
        var locked = await CliRun.Of(_services, [.. _set, "--laast"]);
        var json = await CliRun.Of(_services, [.. _set, "--laast", "--json"]);

        Assert.DoesNotContain("q5", open.Out, StringComparison.Ordinal);
        Assert.Contains("q5", locked.Out, StringComparison.Ordinal);
        Assert.DoesNotContain("q2", locked.Out, StringComparison.Ordinal);
        Assert.DoesNotContain("hemmeligt", locked.Out + locked.Error + json.Out, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_report_can_be_saved_and_never_replaces_another()
    {
        var path = _temp.Write("rapport.md", "gammel");

        var run = await CliRun.Of(_services, [.. _set, "--ud", path]);

        Assert.Equal(0, run.Code);
        Assert.Equal("gammel", await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));
        var report = await File.ReadAllTextAsync(_temp.Combine("rapport (2).md"), TestContext.Current.CancellationToken);
        Assert.Contains("rapport (2).md", run.Out, StringComparison.Ordinal);
        Assert.StartsWith("# ", report, StringComparison.Ordinal);
        Assert.Contains("66,7 %", report, StringComparison.Ordinal);
        Assert.Contains("Næstbedst øverst", report, StringComparison.Ordinal);
        Assert.Contains("ikke, at tallet er sikkert", report, StringComparison.Ordinal); // 100 % of three questions proves little
        Assert.Contains(@"mit \| budget", report, StringComparison.Ordinal); // a bar would break the table
    }

    [Fact]
    public async Task A_report_that_cannot_be_saved_stops_before_the_questions_are_asked()
    {
        var run = await CliRun.Of(_services, [.. _set, "--ai", "--ud", _temp.Combine(@"findes ikke\rapport.md")]);

        Assert.Equal(1, run.Code);
        Assert.Contains("Mappen findes ikke", run.Error, StringComparison.Ordinal);
        Assert.Equal(0, _services.AssistantsMade);
        Assert.Empty(_services.Searched);
    }

    [Fact]
    public async Task With_ai_the_calls_are_counted_and_the_price_is_told()
    {
        _services.Usage = new(5, 1200, 300, 0.0123m);

        var json = await JsonAsync("--ai");

        Assert.True(_services.SearchSettings!.AiEnabled);
        Assert.Equal(4, Number(json, "ai", "questionsAnswered"));
        Assert.Equal(4, Number(json, "ai", "calls"));
        Assert.Equal(1200, Number(json, "ai", "usage", "inputTokens"));
    }

    [Fact]
    public async Task With_ai_a_search_that_fell_back_is_told_and_not_hidden()
    {
        _services.Notice = "Claude er løbet tør for penge.";

        var run = await CliRun.Of(_services, [.. _set, "--ai"]);

        Assert.Contains("Claude er løbet tør for penge.", run.Out, StringComparison.Ordinal);
        Assert.Contains("0 af 4", run.Out, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Ai_without_a_key_stops_instead_of_measuring_something_else()
    {
        _services.Assistant.IsReady = false;

        Assert.Equal(1, (await CliRun.Of(_services, [.. _set, "--ai"])).Code);
    }

    [Fact]
    public async Task Without_ai_claude_is_not_made()
    {
        await JsonAsync();

        Assert.Equal(0, _services.AssistantsMade);
        Assert.False(_services.SearchAssistant!.IsReady);
    }

    [Theory]
    [InlineData("\"expected\": [\"f2\"]", "\"expected\": [\"f9\"]", "f9")]
    [InlineData("\"split\": \"laast\"", "\"split\": \"låst\"", "låst")]
    [InlineData("\"id\": \"q2\"", "\"id\": \"q1\"", "q1")]
    [InlineData("\"person\": \"ali\", \"question\": \"enhj", "\"person\": \"bo\", \"question\": \"enhj", "bo")]
    [InlineData("]", "", "JSON")]
    public async Task A_mistake_in_the_set_stops_the_measuring(string right, string wrong, string told)
    {
        _temp.Write("spoergsmaal.json", Questions.Replace(right, wrong, StringComparison.Ordinal));

        var run = await CliRun.Of(_services, _set);

        Assert.Equal(1, run.Code);
        Assert.Contains(told, run.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Both_files_are_needed() => Assert.Equal(2, (await CliRun.Of(_services, "maal", "--filer", "x.json")).Code);

    private async Task<JsonElement> JsonAsync(params string[] more)
    {
        var run = await CliRun.Of(_services, [.. _set, "--json", .. more]);
        Assert.True(run.Code == 0, run.Error);
        return JsonDocument.Parse(run.Out).RootElement;
    }

    private static double Number(JsonElement json, params string[] path) =>
        path.Aggregate(json, (element, name) => element.GetProperty(name)).GetDouble();
}
