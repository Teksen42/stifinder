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
        Assert.Equal("Flyt 1 fil og smid 2 i papirkurven", tidy.ButtonText);

        tidy.Groups[0].IsSelected = false;
        Assert.Equal("Smid 2 filer i papirkurven", tidy.ButtonText);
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
    });

    [Fact]
    public void Failures_are_listed_and_not_hidden() => UiThread.Run(async () =>
    {
        _tidy.Failures = [new TidyFailure(Root + @"\a.pdf", "Filen er åben i et andet program.")];
        var tidy = await Planned(Move("a.pdf", "Studie"), Move("b.pdf", "Studie"));

        await tidy.ExecuteCommand.ExecuteAsync(null);

        Assert.Equal("1 fil er flyttet, 1 blev liggende", tidy.OutcomeText);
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

    private sealed class FakeTidy : ITidyService
    {
        private readonly List<TidyHistoryItem> _history = [];

        public Func<bool, Task<TidyPlan>> Plan { get; set; } = _ => throw new NotSupportedException();

        public List<IReadOnlyList<TidyItem>> Executed { get; } = [];

        public List<string> Undone { get; } = [];

        public IReadOnlyList<TidyFailure> Failures { get; set; } = [];

        public Exception? ExecuteError { get; set; }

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

        public IReadOnlyList<TidyHistoryItem> History() => _history;

        public Task<UndoOutcome> UndoAsync(string journalId, CancellationToken cancellationToken = default)
        {
            Undone.Add(journalId);
            _history[0] = _history[0] with { Undone = true };
            return Task.FromResult(new UndoOutcome(1, []));
        }
    }
}
