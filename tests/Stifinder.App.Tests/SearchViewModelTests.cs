using Stifinder.App.Navigation;
using Stifinder.App.ViewModels;
using Stifinder.Core.Model;

namespace Stifinder.App.Tests;

public sealed class SearchViewModelTests
{
    private readonly FakeSearch _search = new();
    private readonly FakeAssistant _assistant = new();
    private readonly FakeHost _host = new();

    private SearchViewModel Create() => new(_search, _assistant, _host, debounce: TimeSpan.FromMilliseconds(1));

    private static long[] Ids(SearchViewModel search) => [.. search.Hits.Select(hit => hit.Id)];

    private static SmartAnswer Answer(string question, long? best, params long[] ids) =>
        new(Make.Result(question, ids), UsedAi: true, Explanation: "Fordi den er underskrevet.", BestFileId: best, Notice: null);

    [Fact]
    public void Typing_shows_the_local_hits() => UiThread.Run(async () =>
    {
        _search.Local["kontrakt"] = [3, 1, 2];
        var search = Create();

        search.Question = "kontrakt";
        await search.Idle;

        Assert.Equal([3, 1, 2], Ids(search));
        Assert.Null(search.Selected);
        Assert.Empty(_search.Asked);
        Assert.Equal("3 filer", search.Summary);
    });

    [Fact]
    public void Fast_typing_searches_once() => UiThread.Run(async () =>
    {
        _search.Local["kont"] = [1];
        var search = new SearchViewModel(_search, _assistant, _host, debounce: TimeSpan.FromMilliseconds(80));

        foreach (var text in (string[])["k", "ko", "kon", "kont"])
        {
            search.Question = text;
        }

        await search.Idle;

        Assert.Equal(["kont"], _search.LocalCalls);
    });

    [Fact]
    public void A_late_answer_to_an_old_search_is_thrown_away() => UiThread.Run(async () =>
    {
        _search.Local["a"] = [1, 2, 3];
        _search.Local["ab"] = [9];
        using var gate = new ManualResetEventSlim();
        _search.Gates["a"] = gate;
        var search = Create();

        search.Question = "a";
        while (!_search.LocalCalls.Contains("a"))
        {
            await Task.Delay(1, TestContext.Current.CancellationToken);
        }

        var old = search.Idle;
        search.Question = "ab";
        await search.Idle;
        Assert.True(_search.LocalTokens["a"].IsCancellationRequested);
        gate.Set();
        await old;

        Assert.Equal([9], Ids(search));
    });

    [Fact]
    public void Rows_survive_the_next_key_press_but_enter_asks_the_new_question() => UiThread.Run(async () =>
    {
        _search.Local["k"] = [1, 2, 3];
        _search.Local["ko"] = [2, 3];
        var search = Create();
        search.Question = "k";
        await search.Idle;
        search.MoveDown();
        search.MoveDown();
        var chosen = search.Selected;

        search.Question = "ko";
        await search.Idle;

        Assert.Same(chosen, search.Hits[0]);
        Assert.Null(search.Selected);
    });

    [Fact]
    public void A_chosen_hit_that_claude_leaves_out_is_no_longer_chosen() => UiThread.Run(async () =>
    {
        _search.Local["k"] = [1, 2];
        var answer = _search.Expect("k");
        var search = Create();
        search.Question = "k";
        await search.Idle;
        var enter = search.EnterAsync();
        search.MoveDown();

        answer.SetResult(Answer("k", null, 2));
        await enter;

        Assert.Null(search.Selected);
    });

    [Fact]
    public void Enter_asks_claude_while_the_local_hits_stay() => UiThread.Run(async () =>
    {
        _search.Local["min kontrakt"] = [1, 2, 3];
        var answer = _search.Expect("min kontrakt");
        var search = Create();
        search.Question = "min kontrakt";
        await search.Idle;

        var enter = search.EnterAsync();

        Assert.True(search.IsThinking);
        Assert.Equal([1, 2, 3], Ids(search));

        answer.SetResult(Answer("min kontrakt", 2, 2, 1, 3));
        await enter;

        Assert.False(search.IsThinking);
        Assert.Equal(2, search.Best!.Id);
        Assert.Equal("Fordi den er underskrevet.", search.Explanation);
        Assert.Equal([1, 3], Ids(search));
        Assert.Same(search.Best, search.Selected);
    });

    [Fact]
    public void Enter_right_after_typing_does_not_wait_for_the_local_search_to_be_shown() => UiThread.Run(async () =>
    {
        _search.Local["kontrakt"] = [1, 2];
        var answer = _search.Expect("kontrakt");
        var search = new SearchViewModel(_search, _assistant, _host, debounce: TimeSpan.FromSeconds(30));
        search.Question = "kontrakt";

        var enter = search.EnterAsync();
        while (search.Hits.Count == 0)
        {
            await Task.Delay(1, TestContext.Current.CancellationToken);
        }

        Assert.True(search.IsThinking);
        answer.SetResult(Answer("kontrakt", null, 1, 2));
        await enter;
        Assert.Null(search.Best);
    });

    /// <summary>Without a key the question never reached him, so he cannot be the one to blame.</summary>
    [Fact]
    public void An_error_without_claude_does_not_blame_claude() => UiThread.Run(async () =>
    {
        _assistant.IsReady = false;
        _search.Local["a"] = [1];
        var answer = _search.Expect("a");
        var search = Create();
        search.Question = "a";
        await search.Idle;
        answer.SetException(new InvalidOperationException("boom"));
        await search.EnterAsync();

        Assert.StartsWith("Søgningen gik galt", search.Notice, StringComparison.Ordinal);
        Assert.Equal([1], Ids(search));
    });

    [Fact]
    public void Typing_on_cancels_the_question_to_claude() => UiThread.Run(async () =>
    {
        _search.Local["a"] = [1];
        _search.Local["ab"] = [2];
        var answer = _search.Expect("a");
        var search = Create();
        search.Question = "a";
        await search.Idle;
        var enter = search.EnterAsync();
        while (_search.Asked.Count == 0)
        {
            await Task.Delay(1, TestContext.Current.CancellationToken);
        }

        search.Question = "ab";
        Assert.False(search.IsThinking);
        Assert.True(_search.Asked[0].Token.IsCancellationRequested);
        await search.Idle;
        answer.SetResult(Answer("a", 1, 1));
        await enter;

        Assert.Null(search.Best);
        Assert.Equal([2], Ids(search));
    });

    [Fact]
    public void The_user_can_choose_a_hit_while_claude_thinks_and_keeps_it() => UiThread.Run(async () =>
    {
        _search.Local["a"] = [1, 2, 3];
        var answer = _search.Expect("a");
        var search = Create();
        search.Question = "a";
        await search.Idle;
        var enter = search.EnterAsync();
        search.MoveDown();
        search.MoveDown();
        search.MoveDown();

        answer.SetResult(Answer("a", 1, 1, 2, 3));
        await enter;

        Assert.Equal(3, search.Selected!.Id);
    });

    [Fact]
    public void Enter_on_a_chosen_hit_opens_it_and_ctrl_enter_shows_it() => UiThread.Run(async () =>
    {
        _search.Local["a"] = [1, 2];
        var search = Create();
        search.Question = "a";
        await search.Idle;
        search.MoveDown();

        await search.EnterAsync();
        search.ShowInFolderCommand.Execute(null);

        Assert.Equal([@"C:\x\fil1.pdf"], _host.Opened);
        Assert.Equal(Location.Folder(@"C:\x", @"C:\x\fil1.pdf"), _host.Visited.Single());
        Assert.Empty(_search.Asked);
    });

    [Fact]
    public void Arrows_stop_at_the_ends_and_up_from_the_top_goes_back_to_the_field() => UiThread.Run(async () =>
    {
        _search.Local["a"] = [1, 2];
        var search = Create();
        search.Question = "a";
        await search.Idle;

        search.MoveDown();
        search.MoveDown();
        search.MoveDown();
        Assert.Equal(2, search.Selected!.Id);
        search.MoveUp();
        search.MoveUp();
        Assert.Null(search.Selected);
        search.MoveUp();
        Assert.Null(search.Selected);
    });

    [Fact]
    public void An_error_becomes_a_calm_line_and_the_hits_stay() => UiThread.Run(async () =>
    {
        _search.Local["a"] = [1, 2];
        var answer = _search.Expect("a");
        var search = Create();
        search.Question = "a";
        await search.Idle;
        var enter = search.EnterAsync();

        answer.SetException(new InvalidOperationException("boom"));
        await enter;

        Assert.False(search.IsThinking);
        Assert.Equal([1, 2], Ids(search));
        Assert.False(string.IsNullOrEmpty(search.Notice));
        Assert.DoesNotContain("boom", search.Notice, StringComparison.Ordinal);
    });

    [Fact]
    public void An_error_in_the_local_search_is_told_and_the_next_search_works() => UiThread.Run(async () =>
    {
        _search.Local["b"] = [1];
        _search.Local["a"] = null!;
        var search = Create();

        search.Question = "a";
        await search.Idle;
        Assert.False(string.IsNullOrEmpty(search.Notice));

        search.Question = "b";
        await search.Idle;
        Assert.Null(search.Notice);
        Assert.Equal([1], Ids(search));
    });

    [Fact]
    public void An_empty_field_empties_the_list() => UiThread.Run(async () =>
    {
        _search.Local["a"] = [1];
        var search = Create();
        search.Question = "a";
        await search.Idle;

        search.Question = "  ";
        await search.Idle;

        Assert.Empty(search.Hits);
        Assert.False(search.IsEmptyHanded);
        Assert.Equal(["a"], _search.LocalCalls);
    });

    [Fact]
    public void Nothing_found_is_said_only_when_the_search_is_done() => UiThread.Run(async () =>
    {
        _search.Local["a"] = [];
        var search = Create();
        search.Question = "a";
        Assert.False(search.IsEmptyHanded);
        await search.Idle;
        Assert.True(search.IsEmptyHanded);
    });

    [Fact]
    public void When_nothing_fits_it_is_said_and_the_hits_stay() => UiThread.Run(async () =>
    {
        _search.Local["a"] = [1, 2];
        _search.Fit = 0.2;
        var search = Create();

        search.Question = "a";
        await search.Idle;

        Assert.True(search.IsUnsure);
        Assert.False(search.HasBest);
        Assert.Equal([1, 2], Ids(search));

        _search.Local["ab"] = [1];
        _search.Fit = 0.9;
        search.Question = "ab";
        await search.Idle;
        Assert.False(search.IsUnsure);
    });

    [Fact]
    public void Nothing_fits_is_not_said_in_the_middle_of_a_word() => UiThread.Run(async () =>
    {
        _search.Local["a"] = [1];
        _search.Fit = 0.2;
        var search = new SearchViewModel(_search, _assistant, _host, debounce: TimeSpan.FromMilliseconds(1), calm: TimeSpan.FromSeconds(30));

        search.Question = "a";
        while (search.Hits.Count == 0)
        {
            await Task.Delay(1, TestContext.Current.CancellationToken);
        }

        Assert.False(search.IsUnsure);
        Assert.False(search.Idle.IsCompleted);
    });

    [Fact]
    public void Nothing_fits_is_not_said_while_claude_looks_nor_when_he_has_picked_a_file() => UiThread.Run(async () =>
    {
        _search.Local["a"] = [1, 2];
        _search.Fit = 0.2;
        var answer = _search.Expect("a");
        var search = Create();
        search.Question = "a";
        await search.Idle;
        Assert.True(search.IsUnsure);

        var enter = search.EnterAsync();
        Assert.False(search.IsUnsure);
        answer.SetResult(new(Make.Result("a", 2, 1).WithFit(0.2), true, "Det er den.", 2, null));
        await enter;

        Assert.False(search.IsUnsure);
        Assert.Equal(2, search.Best!.Id);
    });

    [Fact]
    public void When_claude_picks_nothing_his_reason_is_shown() => UiThread.Run(async () =>
    {
        _search.Local["a"] = [1, 2];
        _search.Fit = 0.2;
        var answer = _search.Expect("a");
        var search = Create();
        search.Question = "a";
        await search.Idle;
        var enter = search.EnterAsync();
        answer.SetResult(new(Make.Result("a", 1, 2).WithFit(0.2), true, "Ingen af filerne er en vielsesattest.", null, null));
        await enter;

        Assert.True(search.IsUnsure);
        Assert.False(search.HasBest);
        Assert.Equal("Ingen af filerne er en vielsesattest.", search.LooseExplanation);
        Assert.False(search.CanAskClaude); // he has just answered
        Assert.False(search.ShowAiHint);
    });

    [Fact]
    public void Nothing_fits_is_said_when_claude_fails() => UiThread.Run(async () =>
    {
        _search.Local["a"] = [1];
        _search.Fit = 0.2;
        var answer = _search.Expect("a");
        var search = Create();
        search.Question = "a";
        await search.Idle;
        var enter = search.EnterAsync();
        answer.SetException(new InvalidOperationException("boom"));
        await enter;

        Assert.True(search.IsUnsure);
    });

    [Fact]
    public void Without_hits_the_empty_page_says_it_alone() => UiThread.Run(async () =>
    {
        _search.Local["a"] = [];
        var search = Create();
        search.Question = "a";
        await search.Idle;

        Assert.True(search.IsEmptyHanded);
        Assert.False(search.IsUnsure);
    });

    [Fact]
    public void Without_a_key_the_hint_about_claude_comes_once_and_only_when_nothing_fits() => UiThread.Run(async () =>
    {
        _assistant.IsReady = false;
        _search.Local["a"] = [1];

        var search = await AskWithoutClaudeAsync(fit: 0.9);
        Assert.False(search.ShowAiHint);
        Assert.False(_host.AiHintDismissed);

        search = await AskWithoutClaudeAsync(fit: 0.2);
        Assert.True(search.ShowAiHint);
        Assert.True(_host.AiHintDismissed);

        search.Question = "ab";
        await search.Idle;
        Assert.False(search.ShowAiHint);

        search = await AskWithoutClaudeAsync(fit: 0.2);
        Assert.False(search.ShowAiHint);
    });

    [Fact]
    public void The_hint_about_claude_can_be_closed() => UiThread.Run(async () =>
    {
        _assistant.IsReady = false;
        _search.Local["a"] = [1];
        var search = await AskWithoutClaudeAsync(fit: 0.2);

        search.DismissAiHintCommand.Execute(null);

        Assert.False(search.ShowAiHint);
    });

    private async Task<SearchViewModel> AskWithoutClaudeAsync(double fit)
    {
        _search.Fit = fit;
        _search.Expect("a").SetResult(new SmartAnswer(Make.Result("a", 1).WithFit(fit), false, null, null, null));
        var search = Create();
        search.Question = "a";
        await search.EnterAsync();
        Assert.False(search.IsThinking);
        return search;
    }

    [Fact]
    public void Coming_back_to_a_search_finds_claudes_answer_again() => UiThread.Run(async () =>
    {
        _search.Local["a"] = [1, 2];
        var answer = _search.Expect("a");
        var search = Create();
        search.Question = "a";
        await search.Idle;
        var enter = search.EnterAsync();
        answer.SetResult(Answer("a", 2, 2, 1));
        await enter;

        search.Leave();
        Assert.Equal("", search.Question);
        search.Return("a");
        await search.Idle;

        Assert.Equal("a", search.Question);
        Assert.Equal(2, search.Best!.Id);
        Assert.Single(_search.LocalCalls);
    });

    [Fact]
    public void Yesterday_is_one_day_in_what_was_understood() => UiThread.Run(async () =>
    {
        var today = DateTime.Today;
        _search.Query = SearchQuery.Empty with { FromUtc = today.AddDays(-1).ToUniversalTime(), ToUtc = today.ToUniversalTime() };
        var search = Create();

        search.Question = "filer fra i går";
        await search.Idle;

        Assert.Equal("i går", search.Understood);
    });

    [Fact]
    public void Size_and_the_smallest_first_are_part_of_what_was_understood() => UiThread.Run(async () =>
    {
        const long mb = 1024 * 1024;
        _search.Query = SearchQuery.Empty with { Kinds = new HashSet<FileKind> { FileKind.Pdf }, MinSize = 5 * mb, MaxSize = 1024 * mb, Sort = SortOrder.Smallest };
        var search = Create();

        search.Question = "de mindste pdf'er mellem 5 MB og 1 GB";
        await search.Idle;

        Assert.Equal($"{FileKinds.DanishName(FileKind.Pdf)}  ·  mellem 5 MB og 1 GB  ·  mindste først", search.Understood);
    });

    [Theory]
    [InlineData("Kontrakt.pdf.exe", "Kontrakt.pdf.exe")]
    [InlineData("Kontrakt.pdf                              .exe", "Kontrakt.pdf .exe")]
    [InlineData("Kontrakt\u202Efdp.exe", "Kontraktfdp.exe")]
    public void A_program_dressed_up_as_a_document_is_shown_as_what_it_is(string name, string shown)
    {
        var hit = new SearchHitViewModel(Hit(name), "Overførsler");

        Assert.True(hit.IsDisguised);
        Assert.Equal(shown, hit.ShownName);
        Assert.Equal(name == shown, hit.NameHighlights.Count > 0); // the places belong to the name as it is on the disk
        Assert.StartsWith(shown + ", er et program og ikke et dokument, i Overførsler", hit.SpokenName, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Kontrakt.pdf", false)]
    [InlineData("installer.exe", false)]
    [InlineData("Kontrakt.pdf.exe", true)] // a folder is not run
    public void Everything_else_has_no_mark(string name, bool isFolder)
    {
        var hit = new SearchHitViewModel(Hit(name, isFolder), "Overførsler");

        Assert.False(hit.IsDisguised);
        Assert.Equal(name, hit.ShownName);
        Assert.Single(hit.NameHighlights);
        Assert.DoesNotContain("program og ikke", hit.SpokenName, StringComparison.Ordinal);
    }

    [Fact]
    public void The_mark_follows_the_name_when_the_file_is_renamed()
    {
        var hit = new SearchHitViewModel(Hit("Kontrakt.pdf"), "Overførsler");
        var told = new List<string?>();
        hit.PropertyChanged += (_, e) => told.Add(e.PropertyName);

        hit.Update(Hit("Kontrakt.pdf.exe"));

        Assert.True(hit.IsDisguised);
        Assert.Equal("Kontrakt.pdf.exe", hit.ShownName);
        Assert.Contains(nameof(hit.IsDisguised), told);
        Assert.Contains(nameof(hit.ShownName), told);
    }

    private static SearchHit Hit(string name, bool isFolder = false) =>
        new(
            new FileEntry(1, @"C:\Overførsler\" + name, name, @"C:\Overførsler", isFolder ? "" : Path.GetExtension(name), isFolder ? FileKind.Folder : FileKind.Other, 1, DateTime.UtcNow, DateTime.UtcNow, default),
            1,
            [new TextSpan(0, 8)],
            null,
            [],
            "Navnet passer");
}
