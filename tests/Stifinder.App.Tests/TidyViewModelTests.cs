using Stifinder.App.Navigation;
using Stifinder.App.ViewModels;
using Stifinder.Core.Model;

namespace Stifinder.App.Tests;

public sealed class TidyViewModelTests
{
    private const string Root = @"C:\Users\alma\Overførsler";
    private readonly FakeTidy _tidy = new();
    private readonly FakeAssistant _assistant = new();
    private readonly FakeHost _host = new();

    private TidyViewModel Create() => new(_tidy, _assistant, _host);

    private static TidyItem Move(string name, string folder, bool selected = true) =>
        new(Path.Combine(Root, name), TidyAction.Move, folder, "Passer sammen", selected);

    private static TidyItem Recycle(string name) => new(Path.Combine(Root, name), TidyAction.Recycle, null, "Findes to gange", false);

    private static TidyPlan Plan(params TidyItem[] items) => new(Root, items, false, "Et forslag", null, null);

    private async Task<TidyViewModel> Planned(params TidyItem[] items)
    {
        _tidy.Plan = _ => Task.FromResult(Plan(items));
        var tidy = Create();
        await tidy.OpenAsync(Root);
        return tidy;
    }

    [Fact]
    public void The_plan_is_grouped_by_folder_with_the_recycle_bin_last() => UiThread.Run(async () =>
    {
        var tidy = await Planned(Recycle("kopi (1).pdf"), Move("a.pdf", "Studie"), Move("b.jpg", "Billeder"), Move("c.pdf", "Studie"));

        Assert.Equal(["Studie", "Billeder", "Papirkurv"], tidy.Groups.Select(group => group.Name));
        Assert.Equal([2, 1, 1], tidy.Groups.Select(group => group.Items.Count));
        Assert.True(tidy.Groups[^1].IsRecycle);
        Assert.Equal(false, tidy.Groups[^1].IsSelected);
        Assert.Equal("Flyt 3 filer", tidy.ButtonText);
        Assert.Empty(_tidy.Executed);
    });

    [Fact]
    public void A_group_is_mixed_when_only_some_of_it_is_chosen() => UiThread.Run(async () =>
    {
        var tidy = await Planned(Move("a.pdf", "Studie"), Move("c.pdf", "Studie"));
        var group = tidy.Groups[0];

        Assert.Equal(true, group.IsSelected);
        group.Items[0].IsSelected = false;
        Assert.Null(group.IsSelected);
        Assert.Equal("Flyt 1 fil", tidy.ButtonText);

        group.IsSelected = true;
        Assert.All(group.Items, item => Assert.True(item.IsSelected));
        group.IsSelected = false;
        Assert.All(group.Items, item => Assert.False(item.IsSelected));
        Assert.False(tidy.ExecuteCommand.CanExecute(null));
    });

    [Fact]
    public void The_button_says_when_something_goes_to_the_recycle_bin() => UiThread.Run(async () =>
    {
        var tidy = await Planned(Move("a.pdf", "Studie"), Recycle("x.exe"), Recycle("y.exe"));
        tidy.Groups[^1].IsSelected = true;
        Assert.Equal("Flyt 1 fil og læg 2 i papirkurven", tidy.ButtonText);

        tidy.Groups[0].IsSelected = false;
        Assert.Equal("Læg 2 filer i papirkurven", tidy.ButtonText);
    });

    [Fact]
    public void Only_what_is_chosen_is_carried_out_and_it_can_be_undone() => UiThread.Run(async () =>
    {
        var tidy = await Planned(Move("a.pdf", "Studie"), Move("b.pdf", "Studie"), Recycle("x.exe"));
        tidy.Groups[0].Items[1].IsSelected = false;

        await tidy.ExecuteCommand.ExecuteAsync(null);

        Assert.Equal(["a.pdf"], _tidy.Executed.Single().Select(item => Path.GetFileName(item.SourcePath)));
        Assert.Equal("1 fil er flyttet", tidy.OutcomeText);
        Assert.Empty(tidy.Groups);
        Assert.Single(tidy.History);

        await tidy.UndoCommand.ExecuteAsync(null);
        Assert.Equal(["j1"], _tidy.Undone);
        Assert.False(tidy.CanUndo);
        Assert.True(tidy.History[0].IsUndone);
        Assert.Equal("Fortrudt. Filerne ligger, hvor de lå før.", tidy.OutcomeText);
        Assert.Empty(tidy.Failures);
    });

    [Fact]
    public void An_undo_that_misses_a_file_says_so_and_can_be_tried_again() => UiThread.Run(async () =>
    {
        var tidy = await Planned(Move("a.pdf", "Studie"), Move("b.pdf", "Studie"));
        await tidy.ExecuteCommand.ExecuteAsync(null);
        _tidy.UndoAnswers.Enqueue((new(1, [new(Root + @"\Studie\a.pdf", "Filen ligger ikke længere i Studie.")]), false));

        await tidy.UndoCommand.ExecuteAsync(null);

        Assert.Equal("Ikke alt er lagt tilbage endnu", tidy.OutcomeText);
        Assert.Equal("a.pdf: Filen ligger ikke længere i Studie.", tidy.Failures.Single());
        Assert.True(tidy.UndoCommand.CanExecute(null));
        Assert.Equal("Fortryd igen", tidy.UndoText);
        Assert.False(tidy.History[0].IsUndone);

        await tidy.UndoCommand.ExecuteAsync(null);

        Assert.Equal(["j1", "j1"], _tidy.Undone);
        Assert.Equal("Fortrudt. Filerne ligger, hvor de lå før.", tidy.OutcomeText);
        Assert.Empty(tidy.Failures);
        Assert.False(tidy.UndoCommand.CanExecute(null));
    });

    [Fact]
    public void What_the_user_should_know_after_an_undo_is_shown_and_there_is_nothing_more_to_undo() => UiThread.Run(async () =>
    {
        var tidy = await Planned(Move("a.pdf", "Studie"));
        await tidy.ExecuteCommand.ExecuteAsync(null);
        _tidy.UndoAnswers.Enqueue((new(1, [new(Root + @"\a (2).pdf", "Lagt tilbage som a (2).pdf.")]), true));

        await tidy.UndoCommand.ExecuteAsync(null);

        Assert.Equal("Fortrudt, men læs lige det her:", tidy.OutcomeText);
        Assert.Single(tidy.Failures);
        Assert.False(tidy.CanUndo);
    });

    [Fact]
    public void An_earlier_tidy_up_shows_its_answer_too() => UiThread.Run(async () =>
    {
        _tidy.Earlier("gammel", Root);
        var tidy = Create();
        await tidy.OpenAsync(null);
        _tidy.UndoAnswers.Enqueue((new(3, [new(Root + @"\Studie\a.pdf", "Mappen Studie er væk.")]), false));

        await tidy.UndoEarlierCommand.ExecuteAsync(tidy.History[0]);

        Assert.True(tidy.HasOutcome);
        Assert.Equal("a.pdf: Mappen Studie er væk.", tidy.Failures.Single());
        Assert.True(tidy.CanUndo);

        tidy.ShowFolderCommand.Execute(null);
        Assert.Equal(Location.Folder(Root), _host.Visited.Single());

        await tidy.UndoCommand.ExecuteAsync(null);
        Assert.Equal(["gammel", "gammel"], _tidy.Undone);
        Assert.False(tidy.CanUndo);
    });

    [Fact]
    public void An_undo_that_breaks_down_can_be_tried_again() => UiThread.Run(async () =>
    {
        var tidy = await Planned(Move("a.pdf", "Studie"));
        await tidy.ExecuteCommand.ExecuteAsync(null);
        _tidy.UndoError = new IOException("Disken er væk.");

        await tidy.UndoCommand.ExecuteAsync(null);

        Assert.True(tidy.CanUndo);
        Assert.Equal("1 fil er flyttet", tidy.OutcomeText);
        Assert.Equal("Det gik ikke at fortryde. Ingen filer er slettet. Prøv igen om lidt.", _host.Messages.Single());
    });

    [Fact]
    public void Failures_are_listed_and_not_hidden() => UiThread.Run(async () =>
    {
        _tidy.Failures = [new TidyFailure(Root + @"\a.pdf", "Filen er åben i et andet program.")];
        var tidy = await Planned(Move("a.pdf", "Studie"), Move("b.pdf", "Studie"));

        await tidy.ExecuteCommand.ExecuteAsync(null);

        Assert.Equal("1 fil er flyttet, 1 kom ikke med", tidy.OutcomeText);
        Assert.Equal("a.pdf: Filen er åben i et andet program.", tidy.Failures.Single());
    });

    [Fact]
    public void A_refusal_is_shown_and_there_is_nothing_to_press() => UiThread.Run(async () =>
    {
        _tidy.Plan = _ => Task.FromResult(new TidyPlan(Root, [], false, null, "Det er en kodemappe.", null));
        var tidy = Create();
        await tidy.OpenAsync(Root);

        Assert.Equal("Det er en kodemappe.", tidy.Refusal);
        Assert.False(tidy.HasPlan);
        Assert.False(tidy.ExecuteCommand.CanExecute(null));
    });

    [Fact]
    public void An_empty_plan_says_the_folder_is_tidy() => UiThread.Run(async () =>
    {
        var tidy = await Planned();
        Assert.True(tidy.IsAlreadyTidy);
        Assert.False(tidy.HasPlan);
    });

    [Fact]
    public void Switching_claude_on_makes_a_new_plan_and_drops_the_old() => UiThread.Run(async () =>
    {
        var slow = new TaskCompletionSource<TidyPlan>();
        _tidy.Plan = useAi => useAi ? Task.FromResult(Plan(Move("a.pdf", "Med Claude"))) : slow.Task;
        var tidy = Create();
        tidy.UseClaude = false;
        var first = tidy.OpenAsync(Root);
        Assert.True(tidy.IsPlanning);

        tidy.UseClaude = true;
        await tidy.Idle;
        slow.SetResult(Plan(Move("a.pdf", "Uden Claude")));
        await first;

        Assert.Equal("Med Claude", tidy.Groups.Single().Name);
        Assert.False(tidy.IsPlanning);
    });

    [Fact]
    public void Nothing_is_sent_to_claude_before_the_user_switches_him_on() => UiThread.Run(async () =>
    {
        var asked = new List<bool>();
        _assistant.IsReady = true;
        _tidy.Plan = useAi =>
        {
            asked.Add(useAi);
            return Task.FromResult(Plan(Move("a.pdf", "Studie")));
        };
        var tidy = Create();

        await tidy.OpenAsync(Root);
        Assert.True(tidy.CanUseClaude);
        tidy.UseClaude = true;
        await tidy.Idle;
        await tidy.OpenAsync(Root);

        Assert.Equal([false, true, true], asked);
    });

    [Fact]
    public void Claude_is_off_and_cannot_be_chosen_without_a_key()
    {
        _assistant.IsReady = false;
        var tidy = Create();
        Assert.False(tidy.CanUseClaude);
        Assert.False(tidy.UseClaude);
    }

    [Fact]
    public void An_error_is_told_and_the_plan_stays() => UiThread.Run(async () =>
    {
        var tidy = await Planned(Move("a.pdf", "Studie"));
        _tidy.ExecuteError = new IOException("Disken er væk.");

        await tidy.ExecuteCommand.ExecuteAsync(null);

        Assert.Single(tidy.Groups);
        Assert.False(tidy.IsWorking);
        Assert.Single(_host.Messages);
    });

    [Fact]
    public void An_interrupted_tidy_up_is_told_when_the_program_starts() => UiThread.Run(async () =>
    {
        _tidy.Earlier("en", Root, uncertain: 1);
        _tidy.Earlier("to", @"C:\Users\alma\Skrivebord", uncertain: 2);
        _tidy.Earlier("hel", Root);
        _tidy.Earlier("fortrudt", Root, uncertain: 3, undone: true);
        var tidy = Create();
        Assert.False(tidy.HasInterrupted);

        await tidy.LookForInterruptedAsync();

        Assert.True(tidy.HasInterrupted);
        Assert.Equal(["en", "to"], tidy.Interrupted.Select(note => note.JournalId));
        Assert.Equal(
            $"Oprydningen i {Root} blev afbrudt, og Stifinder ved ikke, hvor 1 fil ligger. Kig i mappen, i dens undermapper og i papirkurven. Fortryd lægger resten tilbage.",
            tidy.Interrupted[0].Text);
        Assert.Contains("ved ikke, hvor 2 filer ligger.", tidy.Interrupted[1].Text, StringComparison.Ordinal);
        Assert.Empty(_host.Visited);
        Assert.Empty(_host.Messages);
    });

    [Fact]
    public void The_tidy_up_page_tells_it_too_and_the_line_goes_when_the_file_turns_up() => UiThread.Run(async () =>
    {
        _tidy.Earlier("en", Root, uncertain: 2);
        var tidy = Create();
        await tidy.OpenAsync(null);
        Assert.Contains("2 filer", tidy.Interrupted.Single().Text, StringComparison.Ordinal);
        Assert.Equal("4 filer flyttet, 2 er måske ikke flyttet", tidy.History[0].WhatText);

        _tidy.Change("en", 1);
        await tidy.OpenAsync(null);
        Assert.Contains("hvor 1 fil ligger", tidy.Interrupted.Single().Text, StringComparison.Ordinal);
        Assert.Equal("4 filer flyttet, 1 er måske ikke flyttet", tidy.History[0].WhatText);

        _tidy.Change("en", 0);
        await tidy.OpenAsync(null);
        Assert.False(tidy.HasInterrupted);
        Assert.Equal("4 filer flyttet", tidy.History[0].WhatText);
    });

    [Fact]
    public void A_closed_line_stays_closed_but_only_for_that_tidy_up() => UiThread.Run(async () =>
    {
        _tidy.Earlier("en", Root, uncertain: 1);
        _tidy.Earlier("to", Root, uncertain: 1);
        var tidy = Create();
        await tidy.LookForInterruptedAsync();

        tidy.CloseNoteCommand.Execute(tidy.Interrupted[0]);

        Assert.Equal(["to"], tidy.Interrupted.Select(note => note.JournalId));
        Assert.Equal(["en"], _host.ClosedNotes);
        Assert.Empty(_tidy.Undone);

        var afterRestart = Create();
        await afterRestart.LookForInterruptedAsync();
        Assert.Equal(["to"], afterRestart.Interrupted.Select(note => note.JournalId));
        await afterRestart.OpenAsync(null);
        Assert.Equal(["to"], afterRestart.Interrupted.Select(note => note.JournalId));
        Assert.Equal(2, afterRestart.History.Count);
    });

    [Fact]
    public void Undo_from_the_line_goes_to_the_page_where_the_answer_is_shown() => UiThread.Run(async () =>
    {
        _tidy.Earlier("en", Root, uncertain: 1);
        var tidy = Create();
        await tidy.LookForInterruptedAsync();
        _tidy.UndoAnswers.Enqueue((new(3, [new(Root + @"\a.pdf", "Det er usikkert, hvor filen er.")]), false));

        await tidy.UndoInterruptedCommand.ExecuteAsync(tidy.Interrupted[0]);

        Assert.Equal([Location.Tidy()], _host.Visited);
        Assert.Equal(["en"], _tidy.Undone);
        Assert.Equal("Ikke alt er lagt tilbage endnu", tidy.OutcomeText);
        Assert.False(tidy.HasInterrupted); // the answer says it, so it is not said twice

        await tidy.LookForInterruptedAsync();
        Assert.True(tidy.HasInterrupted); // back on the front page the answer is gone, and the file still missing

        await tidy.UndoCommand.ExecuteAsync(null);
        Assert.False(tidy.HasInterrupted);
        await tidy.LookForInterruptedAsync();
        Assert.False(tidy.HasInterrupted);
    });

    [Fact]
    public void The_folder_of_an_interrupted_tidy_up_can_be_shown() => UiThread.Run(async () =>
    {
        _tidy.Earlier("en", Root, uncertain: 1);
        var tidy = Create();
        await tidy.LookForInterruptedAsync();

        tidy.ShowInterruptedFolderCommand.Execute(tidy.Interrupted[0]);

        Assert.Equal([Location.Folder(Root)], _host.Visited);
    });

    [Fact]
    public void A_tidy_up_that_is_still_running_is_not_called_interrupted() => UiThread.Run(async () =>
    {
        var tidy = await Planned(Move("a.pdf", "Studie"));
        var running = tidy.ExecuteCommand.ExecuteAsync(null);
        Assert.True(tidy.IsWorking);
        var looks = _tidy.Looks;

        await tidy.LookForInterruptedAsync();

        Assert.Equal(looks, _tidy.Looks);
        await running;
    });

    [Fact]
    public void A_history_that_cannot_be_read_is_no_problem_at_the_start() => UiThread.Run(async () =>
    {
        _tidy.HistoryError = new IOException("Disken er væk.");
        var tidy = Create();

        await tidy.LookForInterruptedAsync();

        Assert.False(tidy.HasInterrupted);
        Assert.Empty(_host.Messages);
    });

    private sealed class FakeTidy : ITidyService
    {
        private readonly List<TidyHistoryItem> _history = [];

        public Func<bool, Task<TidyPlan>> Plan { get; set; } = _ => throw new NotSupportedException();

        public List<IReadOnlyList<TidyItem>> Executed { get; } = [];

        public List<string> Undone { get; } = [];

        public IReadOnlyList<TidyFailure> Failures { get; set; } = [];

        public Exception? ExecuteError { get; set; }

        public Exception? UndoError { get; set; }

        /// <summary>What the next undos answer, and whether everything is back then. Without any, everything is.</summary>
        public Queue<(UndoOutcome Outcome, bool IsUndone)> UndoAnswers { get; } = [];

        public Exception? HistoryError { get; set; }

        public int Looks { get; private set; }

        public void Earlier(string id, string root, int uncertain = 0, bool undone = false) =>
            _history.Add(new(id, root, DateTime.UtcNow.AddDays(-2), 4, 0, undone) { Uncertain = uncertain });

        public void Change(string id, int uncertain)
        {
            var at = _history.FindIndex(item => item.JournalId == id);
            _history[at] = _history[at] with { Uncertain = uncertain };
        }

        public Task<TidyPlan> PlanAsync(string folder, bool useAi, CancellationToken cancellationToken = default) => Plan(useAi);

        public async Task<TidyOutcome> ExecuteAsync(string root, IReadOnlyList<TidyItem> items, IProgress<int>? progress = null, CancellationToken cancellationToken = default)
        {
            await Task.Yield();
            if (ExecuteError is not null)
            {
                throw ExecuteError;
            }

            Executed.Add(items);
            var recycled = items.Count(item => item.Action == TidyAction.Recycle);
            var outcome = new TidyOutcome("j1", items.Count - recycled - Failures.Count, recycled, Failures);
            _history.Insert(0, new TidyHistoryItem("j1", root, DateTime.UtcNow, outcome.Moved, outcome.Recycled, false));
            return outcome;
        }

        public IReadOnlyList<TidyHistoryItem> History()
        {
            Looks++;
            return HistoryError is null ? [.. _history] : throw HistoryError;
        }

        public Task<UndoOutcome> UndoAsync(string journalId, CancellationToken cancellationToken = default)
        {
            if (UndoError is not null)
            {
                return Task.FromException<UndoOutcome>(UndoError);
            }

            Undone.Add(journalId);
            var (outcome, isUndone) = UndoAnswers.TryDequeue(out var next) ? next : (new UndoOutcome(1, []), true);
            var at = _history.FindIndex(item => item.JournalId == journalId);
            _history[at] = _history[at] with { Undone = isUndone, Uncertain = isUndone ? 0 : _history[at].Uncertain };
            return Task.FromResult(outcome);
        }
    }
}
