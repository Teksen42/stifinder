using Stifinder.Core.Model;
using Stifinder.Core.Search;
using Stifinder.Core.Settings;
using Stifinder.Core.Tests.Evaluation;
using Stifinder.Core.Tests.Indexing;

namespace Stifinder.Core.Tests.Search;

public class SmartSearchTests
{
    private readonly FakeAssistant _assistant = new();
    private AppSettings _settings = new();

    private readonly InMemoryFileIndex _index = new FakeFiles()
        .Add(@"Job\Kontrakt café.pdf", text: "Kontrakt med caféen. CPR er skjult her.")
        .Add(@"Job\Kontrakt novafikt.pdf", text: "Kontrakt med novafikt.")
        .Add(@"Job\Velkommen.pdf", text: "Vi glæder os til at se dig.")
        .Add(@"Billeder\ferie.jpg")
        .Build();

    private SmartSearch Create(InMemoryFileIndex? index = null, TimeSpan? timeout = null)
    {
        var time = new FixedTime(FakeFiles.Now);
        index ??= _index;
        return new SmartSearch(new SearchEngine(index, time), new QueryParser(QueryParserTests.Copenhagen), index, _assistant, () => _settings, time)
        {
            Timeout = timeout ?? TimeSpan.FromSeconds(12),
        };
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static string[] Names(SmartAnswer answer) => [.. answer.Result.Hits.Select(hit => hit.Entry.Name)];

    private static Interpretation Read(params string[] words) =>
        new([.. words.Select(word => (IReadOnlyList<string>)[word])], [], [], null, null, null, SortOrder.Relevance);

    [Fact]
    public void Local_search_never_asks_claude()
    {
        var result = Create().SearchLocal("kontrakt novafikt", cancellationToken: Token);

        Assert.Equal("Kontrakt novafikt.pdf", result.Hits[0].Entry.Name);
        Assert.Equal(0, _assistant.Calls);
    }

    [Fact]
    public void Local_search_knows_what_day_it_is()
    {
        var index = new FakeFiles().Add("a.pdf", "2026-11-19T10:00").Add("b.pdf", "2026-11-18T10:00").Build();

        Assert.Equal(["a.pdf"], Create(index).SearchLocal("pdf fra i går", cancellationToken: Token).Hits.Select(hit => hit.Entry.Name));
    }

    [Fact]
    public async Task Without_a_key_the_local_answer_is_given_without_a_notice()
    {
        _assistant.IsReady = false;

        var answer = await Create().AskAsync("kontrakt", Token);

        Assert.False(answer.UsedAi);
        Assert.Null(answer.Notice);
        Assert.Null(answer.BestFileId);
        Assert.Equal(2, answer.Result.Hits.Count);
        Assert.Equal(0, _assistant.Calls);
    }

    [Fact]
    public async Task Claude_reads_the_question_and_puts_the_files_in_order()
    {
        _assistant.Interpret = Read("kontrakt");
        _assistant.Rank = candidates => new RankedAnswer([1, 2], 1, "Det er den fra caféen.");

        var answer = await Create().AskAsync("hvad skrev jeg under på", Token);

        Assert.True(answer.UsedAi);
        Assert.Equal("Det er den fra caféen.", answer.Explanation);
        Assert.Equal(1, answer.BestFileId);
        Assert.Null(answer.Notice);
        Assert.Equal(["Kontrakt café.pdf", "Kontrakt novafikt.pdf"], Names(answer));
        Assert.Equal(new DateOnly(2026, 11, 20), _assistant.Today);
    }

    [Fact]
    public async Task Local_hits_and_claudes_hits_are_put_together()
    {
        _assistant.Interpret = Read("velkommen");
        _assistant.Rank = candidates => candidates.Any(candidate => candidate.Id == 3) ? new RankedAnswer([3], 3, "") : new RankedAnswer([], null, "");

        var answer = await Create().AskAsync("kontrakt", Token);

        Assert.Equal("Velkommen.pdf", Names(answer)[0]);
        Assert.Equal(3, answer.Result.Hits.Count);
        Assert.Equal(3, answer.Result.TotalMatches);
        Assert.Equal(new long[] { 1, 2, 3 }, _assistant.Candidates.Select(candidate => candidate.Id).Order());
    }

    [Fact]
    public async Task The_question_is_read_and_the_local_files_are_put_in_order_at_the_same_time()
    {
        var bothAsked = new TaskCompletionSource();
        _assistant.Interpret = Read("kontrakt");
        _assistant.BeforeInterpreting = bothAsked.Task; // is not read before the files have been shown too
        _assistant.Rank = candidates =>
        {
            bothAsked.TrySetResult();
            return new RankedAnswer([2], 2, "Den med novafikt.");
        };

        var answer = await Create().AskAsync("kontrakt", Token);

        Assert.True(answer.UsedAi);
        Assert.Equal((2, "Den med novafikt."), (answer.BestFileId, answer.Explanation));
        Assert.Equal(["Kontrakt novafikt.pdf", "Kontrakt café.pdf"], Names(answer));
        Assert.Equal(2, _assistant.Calls);
    }

    [Fact]
    public async Task A_choice_that_claudes_own_search_does_not_agree_with_is_made_again_among_all_the_files()
    {
        _assistant.Interpret = Read("velkommen");
        _assistant.Rank = candidates => candidates.Any(candidate => candidate.Id == 3) ? new RankedAnswer([3], 3, "") : new RankedAnswer([1], 1, "");

        var answer = await Create().AskAsync("kontrakt", Token);

        Assert.Equal(3, answer.BestFileId);
        Assert.Equal(3, _assistant.Calls);
    }

    [Fact]
    public async Task When_no_local_file_is_convincing_the_files_claude_thought_of_are_looked_at_too()
    {
        _assistant.Interpret = Read("velkommen");
        _assistant.Rank = candidates => candidates.Any(candidate => candidate.Id == 3) ? new RankedAnswer([3], 3, "") : new RankedAnswer([1], null, "");

        var answer = await Create().AskAsync("kontrakt", Token);

        Assert.Equal(3, answer.BestFileId);
        Assert.Equal(3, _assistant.Calls); // the local files, the question, and all of them
    }

    [Fact]
    public async Task The_same_files_are_not_put_in_order_twice()
    {
        _assistant.Interpret = Read("kontrakt");
        _assistant.Rank = candidates => new RankedAnswer([2], null, "Ingen af dem er sikker.");

        var answer = await Create().AskAsync("kontrakt", Token);

        Assert.Equal(2, _assistant.Calls);
        Assert.Null(answer.BestFileId);
        Assert.Equal("Ingen af dem er sikker.", answer.Explanation);
        Assert.Equal("Kontrakt novafikt.pdf", Names(answer)[0]);
    }

    [Fact]
    public async Task Ids_that_were_not_offered_are_ignored()
    {
        _assistant.Interpret = Read("kontrakt");
        _assistant.Rank = candidates => new RankedAnswer([99, 2, 2, 4], 99, "");

        var answer = await Create().AskAsync("kontrakt", Token);

        Assert.True(answer.UsedAi);
        Assert.Equal(["Kontrakt novafikt.pdf", "Kontrakt café.pdf"], Names(answer));
        Assert.Null(answer.BestFileId);
    }

    [Fact]
    public async Task The_best_file_comes_first_even_when_the_list_says_otherwise()
    {
        _assistant.Interpret = Read("kontrakt");
        _assistant.Rank = candidates => new RankedAnswer([2], 1, "");

        Assert.Equal("Kontrakt café.pdf", Names(await Create().AskAsync("kontrakt", Token))[0]);
    }

    [Fact]
    public async Task An_answer_with_only_unknown_files_is_not_used()
    {
        _assistant.Interpret = Read("kontrakt");
        _assistant.Rank = candidates => new RankedAnswer([77, 78], 77, "Den her!");

        await AssertLocalWithNotice(Create());
    }

    [Fact]
    public async Task Excerpts_are_only_sent_when_the_user_has_said_yes()
    {
        _assistant.Interpret = Read("kontrakt");
        _assistant.Rank = candidates => new RankedAnswer([2], 2, "");

        await Create().AskAsync("kontrakt", Token);
        Assert.NotEmpty(_assistant.Candidates);
        Assert.All(_assistant.Candidates, candidate => Assert.Null(candidate.Excerpt));

        _settings = new AppSettings { AiMaySeeExcerpts = true };
        await Create().AskAsync("kontrakt", Token);
        Assert.Contains(_assistant.Candidates, candidate => candidate.Excerpt!.Contains("Kontrakt med novafikt.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Candidates_are_few_and_do_not_give_the_users_name_away()
    {
        var files = new FakeFiles();
        for (var i = 0; i < 100; i++)
        {
            files.Add($@"Job\Kontrakt {i}.pdf");
        }

        _assistant.Interpret = Read("kontrakt");
        _assistant.Rank = candidates => new RankedAnswer([candidates[0].Id], null, "");

        var answer = await Create(files.Build()).AskAsync("kontrakt", Token);

        Assert.Equal(40, _assistant.Candidates.Count);
        Assert.Equal(100, answer.Result.Hits.Count);
        Assert.All(_assistant.Candidates, candidate => Assert.Equal("Job", candidate.Folder));
    }

    [Theory]
    [InlineData(AssistantError.NoKey)]
    [InlineData(AssistantError.InvalidKey)]
    [InlineData(AssistantError.NoCredit)]
    [InlineData(AssistantError.RateLimited)]
    [InlineData(AssistantError.Offline)]
    [InlineData(AssistantError.Refused)]
    [InlineData(AssistantError.BadAnswer)]
    [InlineData(AssistantError.Other)]
    public async Task Every_failure_gives_the_local_answer_and_a_notice(AssistantError error)
    {
        _assistant.Fail = () => throw new AssistantException(error, "internal detail");

        var answer = await AssertLocalWithNotice(Create());

        Assert.DoesNotContain("internal detail", answer.Notice, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Failure_while_ranking_also_gives_the_local_answer()
    {
        _assistant.Interpret = Read("velkommen");
        _assistant.Rank = candidates => throw new AssistantException(AssistantError.BadAnswer, "x");

        await AssertLocalWithNotice(Create());
    }

    [Fact]
    public async Task An_unexpected_failure_is_not_shown_to_the_user()
    {
        _assistant.Fail = () => throw new HttpRequestException("boom");

        await AssertLocalWithNotice(Create());
    }

    [Fact]
    public async Task Claude_does_not_get_forever()
    {
        _assistant.NeverAnswers = true;

        var answer = await AssertLocalWithNotice(Create(timeout: TimeSpan.FromMilliseconds(50)));

        Assert.Contains("tid", answer.Notice, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_user_can_give_up()
    {
        _assistant.NeverAnswers = true;
        using var source = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Create().AskAsync("kontrakt", source.Token));
    }

    [Theory]
    [MemberData(nameof(CprSpellings.Always), MemberType = typeof(CprSpellings))]
    [MemberData(nameof(CprSpellings.WhenSent), MemberType = typeof(CprSpellings))]
    public async Task A_cpr_number_never_leaves_the_computer(string number)
    {
        var entry = new FileEntry(
            1, $@"C:\Sager\{number}\Kontrakt {number}.pdf", $"Kontrakt {number}.pdf", $@"C:\Sager\{number}", "pdf", FileKind.Pdf, 10, DateTime.UnixEpoch, DateTime.UnixEpoch, ContentState.Indexed);
        var index = new InMemoryFileIndex([entry], new Dictionary<long, string> { [1] = $"Kontrakt med {number}, og så videre" });
        _settings = new AppSettings { AiMaySeeExcerpts = true };
        _assistant.Interpret = Read("kontrakt");
        _assistant.Rank = candidates => new RankedAnswer([1], 1, "");

        var answer = await Create(index).AskAsync($"kontrakt {number}", Token);

        Assert.True(answer.UsedAi);
        Assert.Equal(["kontrakt", "kontrakt"], _assistant.Questions);
        var sent = Assert.Single(_assistant.Candidates);
        Assert.Equal(("Kontrakt [CPR].pdf", @"C:\Sager\[CPR]"), (sent.Name, sent.Folder));
        Assert.Contains("[CPR], og så videre", sent.Excerpt, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("010203-1234")]
    [InlineData("01-02-2003\u20111234")]
    public async Task Nothing_to_ask_about_means_no_call(string question)
    {
        await Create().AskAsync(question, Token);

        Assert.Equal(0, _assistant.Calls);
    }

    [Fact]
    public async Task No_files_means_nothing_to_put_in_order()
    {
        _assistant.Interpret = Read("zebrafinke");

        var answer = await Create().AskAsync("zebra", Token);

        Assert.Empty(answer.Result.Hits);
        Assert.Null(answer.Notice);
        Assert.Equal(1, _assistant.Calls);
    }

    private static async Task<SmartAnswer> AssertLocalWithNotice(SmartSearch search)
    {
        var local = search.SearchLocal("kontrakt", cancellationToken: Token);
        var answer = await search.AskAsync("kontrakt", Token);

        Assert.False(answer.UsedAi);
        Assert.Null(answer.Explanation);
        Assert.Null(answer.BestFileId);
        Assert.False(string.IsNullOrWhiteSpace(answer.Notice));
        Assert.Equal(local.Hits.Select(hit => hit.Entry.Id), answer.Result.Hits.Select(hit => hit.Entry.Id));
        return answer;
    }

    private sealed class FakeAssistant : IAssistant
    {
        public bool IsReady { get; set; } = true;

        public Interpretation Interpret { get; set; } = Read();

        public Func<IReadOnlyList<RankCandidate>, RankedAnswer> Rank { get; set; } = _ => new RankedAnswer([], null, "");

        public Action? Fail { get; set; }

        public bool NeverAnswers { get; set; }

        public Task BeforeInterpreting { get; set; } = Task.CompletedTask;

        public int Calls { get; private set; }

        public DateOnly Today { get; private set; }

        public List<string> Questions { get; } = [];

        public IReadOnlyList<RankCandidate> Candidates { get; private set; } = [];

        public async Task<Interpretation> InterpretAsync(string question, DateOnly today, CancellationToken cancellationToken = default)
        {
            Calls++;
            Today = today;
            Questions.Add(question);
            Fail?.Invoke();
            await BeforeInterpreting.WaitAsync(cancellationToken);
            if (NeverAnswers)
            {
                await new TaskCompletionSource().Task; // does not even listen to the cancellation token
            }

            return Interpret;
        }

        public Task<RankedAnswer> RankAsync(string question, IReadOnlyList<RankCandidate> candidates, CancellationToken cancellationToken = default)
        {
            Calls++;
            Questions.Add(question);
            Candidates = candidates;
            return Task.FromResult(Rank(candidates));
        }

        public Task<TidySuggestion> SuggestTidyAsync(string folderName, IReadOnlyList<TidyFile> files, IReadOnlyList<string> existingFolders, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task TestAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
