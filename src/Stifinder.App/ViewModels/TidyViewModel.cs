using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Stifinder.App.Navigation;
using Stifinder.App.Text;
using Stifinder.Core.Model;
using static Stifinder.Core.Text.Speech;

namespace Stifinder.App.ViewModels;

/// <summary>A plan the user goes through. Nothing happens to the files before <see cref="ExecuteCommand"/>.</summary>
internal sealed partial class TidyViewModel : ObservableObject, IDisposable
{
    private readonly ITidyService _tidy;
    private readonly IAssistant _assistant;
    private readonly IWindowHost _host;
    private CancellationTokenSource _planning = new();
    private string? _journalId;
    private string? _outcomeRoot;
    private IReadOnlyList<TidyHistoryItem> _loaded = [];
    private int _loads;

    public TidyViewModel(ITidyService tidy, IAssistant assistant, IWindowHost host)
    {
        _tidy = tidy;
        _assistant = assistant;
        _host = host;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FolderText), nameof(HasFolder))]
    [NotifyCanExecuteChangedFor(nameof(PlanAgainCommand))]
    public partial string? Folder { get; private set; }

    public bool HasFolder => Folder is not null;

    public string FolderText => Folder is null ? "" : _host.FriendlyPath(Folder);

    /// <summary>Off from the start. A plan is made as soon as a folder is opened, and names must not leave the computer unasked.</summary>
    [ObservableProperty]
    public partial bool UseClaude { get; set; }

    public bool CanUseClaude => _assistant.IsReady;

    public ObservableCollection<TidyGroupViewModel> Groups { get; } = [];

    /// <summary>The groups and their files as one flat list, so thousands of rows can be shown without drawing them all.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<object> Rows { get; private set; } = [];

    public ObservableCollection<TidyHistoryViewModel> History { get; } = [];

    /// <summary>What to know about single files after a tidy-up or an undo.</summary>
    public ObservableCollection<string> Failures { get; } = [];

    public bool HasHistory => History.Count > 0;

    /// <summary>The tidy-ups that were stopped in the middle, with files nobody can vouch for. Also shown on the front page.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasInterrupted))]
    public partial IReadOnlyList<InterruptedTidyViewModel> Interrupted { get; private set; } = [];

    public bool HasInterrupted => Interrupted.Count > 0;

    [ObservableProperty]
    public partial bool IsPlanning { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExecuteCommand), nameof(PlanAgainCommand))]
    public partial bool IsWorking { get; private set; }

    /// <summary>From 0 to 1 while the files are moved.</summary>
    [ObservableProperty]
    public partial double Progress { get; private set; }

    [ObservableProperty]
    public partial string? Summary { get; private set; }

    [ObservableProperty]
    public partial string? Refusal { get; private set; }

    [ObservableProperty]
    public partial string? Notice { get; private set; }

    [ObservableProperty]
    public partial bool IsAlreadyTidy { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasOutcome))]
    public partial string? OutcomeText { get; private set; }

    public bool HasOutcome => OutcomeText is not null;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(UndoCommand))]
    public partial bool CanUndo { get; private set; }

    [ObservableProperty]
    public partial string UndoText { get; private set; } = Say("Fortryd", "Undo");

    public bool HasPlan => Groups.Count > 0;

    public string ButtonText
    {
        get
        {
            var move = Chosen(TidyAction.Move);
            var recycle = Chosen(TidyAction.Recycle);
            return (move, recycle) switch
            {
                (0, 0) => Say("Vælg noget at flytte", "Choose something to move"),
                (_, 0) => Say($"Flyt {OnScreen.Files(move)}", $"Move {OnScreen.Files(move)}"),
                (0, _) => Say($"Læg {OnScreen.Files(recycle)} i papirkurven", $"Put {OnScreen.Files(recycle)} in the Recycle Bin"),
                _ => Say(
                    $"Flyt {OnScreen.Files(move)} og læg {OnScreen.Number(recycle)} i papirkurven",
                    $"Move {OnScreen.Files(move)} and put {OnScreen.Number(recycle)} in the Recycle Bin"),
            };
        }
    }

    /// <summary>Completes when the newest plan is ready.</summary>
    public Task Idle { get; private set; } = Task.CompletedTask;

    public Task OpenAsync(string? folder)
    {
        OutcomeText = null;
        CanUndo = false;
        Failures.Clear();
        _outcomeRoot = null;
        OnPropertyChanged(nameof(CanUseClaude));
        LoadHistory();
        Folder = folder;
        if (folder is null)
        {
            CancelPlanning();
            Reset();
            return Task.CompletedTask;
        }

        return Idle = PlanAsync(folder);
    }

    /// <summary>For the front page. The history looks for files on the disk, so it is read in the background.</summary>
    public async Task LookForInterruptedAsync()
    {
        // A file that is on its way right now would look like one that is lost.
        if (IsWorking)
        {
            return;
        }

        var load = ++_loads;
        try
        {
            var items = await Task.Run(_tidy.History);
            if (load == _loads && !IsWorking)
            {
                _loaded = items;
                ShowInterrupted(answered: null);
            }
        }
        catch (Exception e)
        {
            Log.Error("Historik", e);
        }
    }

    public void Dispose()
    {
        _planning.Cancel();
        _planning.Dispose();
    }

    partial void OnUseClaudeChanged(bool value)
    {
        if (Folder is not null && !IsWorking && !HasOutcome)
        {
            Idle = PlanAsync(Folder);
        }
    }

    private bool CanPlan => HasFolder && !IsWorking;

    [RelayCommand(CanExecute = nameof(CanPlan))]
    private Task PlanAgainAsync() => OpenAsync(Folder);

    [RelayCommand]
    private void ChooseFolder(string folder) => _host.Go(Location.Tidy(folder));

    [RelayCommand]
    private void ShowFolder()
    {
        if ((_outcomeRoot ?? Folder) is { } folder)
        {
            _host.Go(Location.Folder(folder));
        }
    }

    private bool CanExecuteNow() => !IsWorking && HasPlan && Groups.Any(group => group.Items.Any(item => item.IsSelected));

    [RelayCommand(CanExecute = nameof(CanExecuteNow))]
    private async Task ExecuteAsync()
    {
        var items = Groups.SelectMany(group => group.Items).Where(item => item.IsSelected).Select(item => item.Item).ToList();
        IsWorking = true;
        Progress = 0;
        _host.LetGoOfFiles();
        try
        {
            var progress = new Progress<int>(done => Progress = (double)done / items.Count);
            var root = Folder!;
            var outcome = await Task.Run(() => _tidy.ExecuteAsync(root, items, progress));
            _journalId = outcome.JournalId;
            Reset();
            ShowFailures(outcome.Failures);
            OutcomeText = Describe(outcome);
            UndoText = Say("Fortryd", "Undo");
            LoadHistory();

            // A file Windows never answered about is not counted as moved, but the undo looks for it too.
            CanUndo = History.Any(entry => entry.JournalId == _journalId && !entry.IsUndone);
        }
        catch (Exception e)
        {
            Log.Error("Oprydning", e);
            _host.Tell(Say(
                "Oprydningen stoppede. Ingen filer er slettet, og det, der nåede at blive flyttet, kan lægges tilbage under Historik.",
                "The tidy-up stopped. No files are deleted, and what was moved can be put back under History."));
            LoadHistory();
        }
        finally
        {
            IsWorking = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanUndo))]
    private Task UndoAsync() => UndoJournalAsync(_journalId!, _outcomeRoot ?? Folder!);

    [RelayCommand]
    private Task UndoEarlierAsync(TidyHistoryViewModel entry) => UndoJournalAsync(entry.JournalId, entry.Root);

    /// <summary>The answer is shown on the tidy-up page, so that is where the user is taken.</summary>
    [RelayCommand]
    private Task UndoInterruptedAsync(InterruptedTidyViewModel note)
    {
        _host.Go(Location.Tidy());
        return UndoJournalAsync(note.JournalId, note.Root);
    }

    [RelayCommand]
    private void ShowInterruptedFolder(InterruptedTidyViewModel note) => _host.Go(Location.Folder(note.Root));

    /// <summary>A file that is gone for good would be told about for ever. The journal is left as it is.</summary>
    [RelayCommand]
    private void CloseNote(InterruptedTidyViewModel note)
    {
        _host.CloseTidyNote(note.JournalId);
        Interrupted = [.. Interrupted.Where(other => other != note)];
    }

    /// <summary>
    /// The tidy-up stays open until the core says that everything is back, so the user can find the file that is missing
    /// and undo once more.
    /// </summary>
    private async Task UndoJournalAsync(string journalId, string root)
    {
        var couldUndo = CanUndo;
        CanUndo = false;
        _host.LetGoOfFiles();
        try
        {
            var outcome = await Task.Run(() => _tidy.UndoAsync(journalId));
            LoadHistory();
            var isUndone = History.All(entry => entry.JournalId != journalId || entry.IsUndone);
            (_journalId, _outcomeRoot) = (journalId, root);
            ShowFailures(outcome.Failures);
            OutcomeText = (isUndone, outcome.Failures.Count) switch
            {
                (true, 0) => Say("Fortrudt. Filerne ligger, hvor de lå før.", "Undone. The files are where they were before."),
                (true, _) => Say("Fortrudt, men læs lige det her:", "Undone, but please read this:"),
                _ => Say("Ikke alt er lagt tilbage endnu", "Not everything has been put back yet"),
            };
            UndoText = Say("Fortryd igen", "Undo again");
            CanUndo = !isUndone;
            ShowInterrupted(answered: journalId);
            if (outcome.Restored > 0)
            {
                _host.Tell(Say($"{OnScreen.Count(outcome.Restored, "fil er", "filer er")} lagt tilbage", $"{OnScreen.Count(outcome.Restored, "file is", "files are")} back in place"));
            }
        }
        catch (Exception e)
        {
            Log.Error("Fortryd", e);
            _host.Tell(Say("Det gik ikke at fortryde. Ingen filer er slettet. Prøv igen om lidt.", "The undo did not work. No files are deleted. Try again in a moment."));
            CanUndo = couldUndo;
            LoadHistory();
        }
    }

    private void ShowFailures(IReadOnlyList<TidyFailure> failures)
    {
        Failures.Clear();
        foreach (var failure in failures)
        {
            Failures.Add(Path.GetFileName(failure.Path) is { Length: > 0 } name ? $"{name}: {failure.Message}" : failure.Message);
        }
    }

    private async Task PlanAsync(string folder)
    {
        CancelPlanning();
        var token = _planning.Token;
        IsPlanning = true;
        Reset();
        OutcomeText = null;
        try
        {
            var useAi = UseClaude && CanUseClaude;
            var plan = await Task.Run(() => _tidy.PlanAsync(folder, useAi, token), token);
            token.ThrowIfCancellationRequested();
            Show(plan);
        }
        catch (OperationCanceledException)
        {
            // A newer plan has taken over.
        }
        catch (Exception e)
        {
            Log.Error("Oprydningsplan", e);
            if (!token.IsCancellationRequested)
            {
                Refusal = Say(
                    "Der kunne ikke laves et forslag til mappen. Filerne er ikke rørt. Prøv igen om lidt.",
                    "A suggestion for the folder could not be made. The files have not been touched. Try again in a moment.");
            }
        }
        finally
        {
            if (!token.IsCancellationRequested)
            {
                IsPlanning = false;
            }
        }
    }

    private void Show(TidyPlan plan)
    {
        Summary = plan.Summary;
        Refusal = plan.Refusal;
        Notice = plan.Notice;
        var groups = plan.Items
            .GroupBy(item => item.Action == TidyAction.Recycle ? null : item.TargetFolder)
            .Select(group => new TidyGroupViewModel(group.Key, group, OnSelectionChanged, BuildRows))
            .OrderBy(group => group.IsRecycle)
            .ThenByDescending(group => group.Items.Count);
        foreach (var group in groups)
        {
            Groups.Add(group);
        }

        BuildRows();

        IsAlreadyTidy = plan.Refusal is null && plan.Items.Count == 0;
        OnSelectionChanged();
    }

    private void Reset()
    {
        Groups.Clear();
        BuildRows();
        Summary = null;
        Refusal = null;
        Notice = null;
        IsAlreadyTidy = false;
        OnSelectionChanged();
    }

    private void BuildRows() => Rows = [.. Groups.SelectMany(group => group.IsOpen ? group.Items.Prepend<object>(group) : [group])];

    private void OnSelectionChanged()
    {
        OnPropertyChanged(nameof(HasPlan));
        OnPropertyChanged(nameof(ButtonText));
        ExecuteCommand.NotifyCanExecuteChanged();
    }

    private void LoadHistory()
    {
        _loads++;
        _loaded = _tidy.History();
        CollectionSync.Apply(
            History,
            _loaded,
            row => row.JournalId,
            item => item.JournalId,
            item => new TidyHistoryViewModel(item, _host.FriendlyPath(item.Root)),
            (row, item) => row.Update(item));
        OnPropertyChanged(nameof(HasHistory));
        ShowInterrupted(answered: null);
    }

    /// <param name="answered">The tidy-up whose missing files the card on the page tells about already.</param>
    private void ShowInterrupted(string? answered)
    {
        InterruptedTidyViewModel[] notes =
        [
            .. _loaded
                .Where(item => item is { Undone: false, Uncertain: > 0 } && item.JournalId != answered && !_host.IsTidyNoteClosed(item.JournalId))
                .Select(item => new InterruptedTidyViewModel(
                    item.JournalId,
                    item.Root,
                    Say(
                        $"Oprydningen i {_host.FriendlyPath(item.Root)} blev afbrudt, og Stifinder ved ikke, hvor {OnScreen.Files(item.Uncertain)} ligger. ",
                        $"The tidy-up of {_host.FriendlyPath(item.Root)} was interrupted, and Stifinder does not know where {OnScreen.Files(item.Uncertain)} ended up. ")
                    + Say(
                        "Kig i mappen, i dens undermapper og i papirkurven. Fortryd lægger resten tilbage.",
                        "Look in the folder, in its subfolders and in the Recycle Bin. Undo puts the rest back."))),
        ];
        if (!notes.SequenceEqual(Interrupted)) // the same lines must not blink each time the page is opened
        {
            Interrupted = notes;
        }
    }

    private void CancelPlanning()
    {
        _planning.Cancel();
        _planning = new CancellationTokenSource();
        IsPlanning = false;
    }

    private int Chosen(TidyAction action) => Groups.Sum(group => group.Items.Count(item => item.IsSelected && item.Item.Action == action));

    private static string Describe(TidyOutcome outcome)
    {
        var parts = new List<string>();
        string Some(int count) => parts.Count == 0 ? OnScreen.Files(count) : OnScreen.Number(count);
        if (outcome.Moved > 0)
        {
            parts.Add(Say($"{OnScreen.Count(outcome.Moved, "fil er", "filer er")} flyttet", $"{OnScreen.Count(outcome.Moved, "file is", "files are")} moved"));
        }

        if (outcome.Recycled > 0)
        {
            parts.Add(Say($"{Some(outcome.Recycled)} ligger i papirkurven", $"{Some(outcome.Recycled)} in the Recycle Bin"));
        }

        if (outcome.Failures.Count > 0)
        {
            // Not "blev liggende": Windows may have failed to say where one of them is.
            parts.Add(Say($"{Some(outcome.Failures.Count)} kom ikke med", $"{Some(outcome.Failures.Count)} left out"));
        }

        return parts.Count == 0 ? Say("Ingen filer blev flyttet", "No files were moved") : string.Join(", ", parts);
    }
}
