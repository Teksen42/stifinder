using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Stifinder.App.Navigation;
using Stifinder.App.Text;
using Stifinder.Core.Model;
using static Stifinder.Core.Text.Speech;

namespace Stifinder.App.ViewModels;

/// <summary>
/// The search field and its hits. Local hits follow the typing; Enter asks the whole question, and the local hits
/// stay usable until the answer comes.
/// </summary>
internal sealed partial class SearchViewModel : ObservableObject, IDisposable
{
    private static string WentWrong => Say("Søgningen gik galt. Prøv at skrive det på en anden måde.", "The search went wrong. Try to write it another way.");

    private readonly ISmartSearch _search;
    private readonly IAssistant _assistant;
    private readonly IWindowHost _host;
    private readonly PathSearch? _paths;
    private readonly TimeSpan _debounce;
    private readonly TimeSpan _calm;
    private CancellationTokenSource _typing = new();
    private CancellationTokenSource _asking = new();
    private string _shownFor = "";
    private string? _answeredFor;
    private bool _isPath;
    private bool _isRestoring;

    /// <param name="paths">For a path instead of a question. Without it, a path is a question like any other.</param>
    /// <param name="debounce">The pause in the typing before the search starts.</param>
    /// <param name="calm">The further pause before it is said that nothing fits.</param>
    public SearchViewModel(ISmartSearch search, IAssistant assistant, IWindowHost host, PathSearch? paths = null, TimeSpan? debounce = null, TimeSpan? calm = null)
    {
        _search = search;
        _assistant = assistant;
        _host = host;
        _paths = paths;
        _debounce = debounce ?? TimeSpan.FromMilliseconds(60);
        _calm = calm ?? _debounce * 8;
    }

    /// <summary>Raised when there are other hits, or another one is chosen.</summary>
    public event EventHandler? HitsChanged;

    /// <summary>The text in the search field.</summary>
    [ObservableProperty]
    public partial string Question { get; set; } = "";

    public ObservableCollection<SearchHitViewModel> Hits { get; } = [];

    /// <summary>Claude's pick, lifted out of the list.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasBest), nameof(LooseExplanation))]
    public partial SearchHitViewModel? Best { get; private set; }

    public bool HasBest => Best is not null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LooseExplanation))]
    public partial string? Explanation { get; private set; }

    /// <summary>What Claude said when he did not pick a file.</summary>
    public string? LooseExplanation => HasBest ? null : Explanation;

    [ObservableProperty]
    public partial string? Notice { get; private set; }

    /// <summary>What was understood from the question: "kontrakt · Novafikt · PDF".</summary>
    [ObservableProperty]
    public partial string? Understood { get; private set; }

    [ObservableProperty]
    public partial string Summary { get; private set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanAskClaude))]
    public partial bool IsThinking { get; private set; }

    [ObservableProperty]
    public partial bool IsEmptyHanded { get; private set; }

    /// <summary>True when the hits are only the nearest there is, and Claude has not picked one of them.</summary>
    public bool FitsBadly { get; private set; }

    /// <summary>True when the window says so. That comes a little later than <see cref="FitsBadly"/>.</summary>
    [ObservableProperty]
    public partial bool IsUnsure { get; private set; }

    public string UnsureText => _isPath ? Say(
        "Den sti findes ikke. Det her ligner mest:",
        "That path does not exist. These are the closest:") : Say(
        "Jeg fandt ikke noget, der passer godt. Det her ligner mest:",
        "Nothing fits well. These are the closest:");

    [ObservableProperty]
    public partial bool ShowAiHint { get; private set; }

    /// <summary>True when Enter would send the question to Claude, so the window can say so.</summary>
    public bool CanAskClaude => _assistant.IsReady && !_isPath && !IsThinking && !HasBest && _shownFor.Length > 0 && _answeredFor != _shownFor;

    /// <summary>What a screen reader says about the field.</summary>
    public string SpokenHelp => Say(
        "Skriv, hvad du leder efter. Pil ned går til resultaterne.",
        "Type what you are looking for. The down arrow goes to the results.") + (_assistant.IsReady ? Say(" Enter spørger Claude.", " Enter asks Claude.") : "");

    [ObservableProperty]
    public partial SearchHitViewModel? Selected { get; set; }

    /// <summary>True when the user has chosen the hit himself. Space then belongs to the hit and not to the text.</summary>
    public bool IsPicked { get; private set; }

    /// <summary>Completes when the hits for the present text are shown.</summary>
    public Task Idle { get; private set; } = Task.CompletedTask;

    partial void OnSelectedChanged(SearchHitViewModel? oldValue, SearchHitViewModel? newValue)
    {
        if (oldValue is not null)
        {
            oldValue.IsChosen = false;
        }

        if (newValue is not null)
        {
            newValue.IsChosen = true;
        }
        else
        {
            IsPicked = false;
        }

        OpenCommand.NotifyCanExecuteChanged();
        ShowInFolderCommand.NotifyCanExecuteChanged();
    }

    partial void OnQuestionChanged(string value)
    {
        if (_isRestoring)
        {
            return;
        }

        CancelAsking();
        Renew(ref _typing);
        Selected = null; // Enter belongs to the new question now
        if (string.IsNullOrWhiteSpace(value))
        {
            Clear();
            Idle = Task.CompletedTask;
            return;
        }

        Idle = SearchAfterPauseAsync(value, _typing.Token);
    }

    /// <summary>Enter in the field: opens the chosen hit or the path that was typed, or else asks.</summary>
    public Task EnterAsync()
    {
        if (Selected is not null)
        {
            Open(null);
            return Task.CompletedTask;
        }

        return _paths is not null && PathSearch.IsPath(Question) ? GoToPathAsync() : AskAsync();
    }

    public void MoveDown() => Pick(Selected is null
        ? Best ?? Hits.FirstOrDefault()
        : Hits.ElementAtOrDefault(Hits.IndexOf(Selected) + 1) ?? Selected);

    public void MoveUp()
    {
        if (Selected is null || ReferenceEquals(Selected, Best))
        {
            Selected = null;
            return;
        }

        var index = Hits.IndexOf(Selected);
        Pick(index > 0 ? Hits[index - 1] : Best);
    }

    /// <summary>The user chooses a hit with the arrows or the mouse.</summary>
    public void Pick(SearchHitViewModel? hit)
    {
        IsPicked = hit is not null;
        Selected = hit;
        HitsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Empties the field but keeps the hits, so <see cref="Return"/> finds the same answer.</summary>
    public void Leave()
    {
        CancelAsking();
        Renew(ref _typing);
        SetQuietly("");
    }

    public void Return(string question)
    {
        if (question == _shownFor)
        {
            SetQuietly(question);
            return;
        }

        Question = question;
    }

    public void Dispose()
    {
        _typing.Cancel();
        _typing.Dispose();
        _asking.Cancel();
        _asking.Dispose();
    }

    private bool HasTarget(SearchHitViewModel? hit) => (hit ?? Selected) is not null;

    [RelayCommand(CanExecute = nameof(HasTarget))]
    private void Open(SearchHitViewModel? hit) => _host.Open((hit ?? Selected)!.Path);

    [RelayCommand(CanExecute = nameof(HasTarget))]
    private void ShowInFolder(SearchHitViewModel? hit)
    {
        var target = (hit ?? Selected)!;
        _host.Go(Location.Folder(target.Hit.Entry.Directory, target.Path));
    }

    [RelayCommand]
    private void DismissAiHint() => ShowAiHint = false;

    [RelayCommand]
    private void OpenSettings() => _host.Go(Location.Settings);

    /// <summary>Puts an example in the field and asks it.</summary>
    [RelayCommand]
    private Task TryExample(string question)
    {
        Question = question;
        return AskAsync();
    }

    private async Task GoToPathAsync()
    {
        var question = Question;
        if (_shownFor != question)
        {
            Renew(ref _typing);
            Idle = SearchAtOnceAsync(question, _typing.Token);
            await Idle;
            if (Question != question)
            {
                return; // The user typed on.
            }
        }

        if (!_isPath)
        {
            await AskAsync(); // It only had a backslash in it.
        }
        else if (Hits.Where(hit => hit.Hit.Fit == 1).ToList() is [var only])
        {
            _host.Open(only.Path);
        }
        else
        {
            IsUnsure = FitsBadly;
        }
    }

    private async Task SearchAfterPauseAsync(string question, CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(_debounce, cancellationToken);
            await SearchNowAsync(question, cancellationToken);
            if (FitsBadly && !IsUnsure)
            {
                // Half a word seldom fits, so whoever is still typing is not told.
                await Task.Delay(_calm, cancellationToken);
                IsUnsure = FitsBadly && !IsThinking;
            }
        }
        catch (OperationCanceledException)
        {
            // A newer search has taken over.
        }
    }

    private async Task SearchNowAsync(string question, CancellationToken cancellationToken)
    {
        SearchResult result;
        try
        {
            var path = _paths is null || !PathSearch.IsPath(question) ? null : await Task.Run(() => _paths.Find(question, cancellationToken), cancellationToken);
            result = path ?? await Task.Run(() => _search.SearchLocal(question, cancellationToken: cancellationToken), cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            _isPath = path is not null;
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Log.Error("Søgning", e);
            Notice = WentWrong;
            return;
        }

        Best = null;
        Explanation = null;
        Notice = null;
        _answeredFor = null;
        ShowAiHint &= question == _shownFor;
        Show(question, result, best: null);
    }

    private async Task AskAsync()
    {
        var question = Question;
        if (string.IsNullOrWhiteSpace(question))
        {
            return;
        }

        Renew(ref _asking);
        var token = _asking.Token;
        IsThinking = _assistant.IsReady;
        IsUnsure &= !IsThinking; // Claude may find it

        // The local hits are shown first, also when Enter comes before the pause after typing is over.
        Renew(ref _typing);
        if (_shownFor != question)
        {
            Idle = SearchAtOnceAsync(question, _typing.Token);
        }

        try
        {
            var answer = await Task.Run(() => _search.AskAsync(question, token), token);
            await Idle;
            token.ThrowIfCancellationRequested();
            var best = answer.BestFileId is { } id ? answer.Result.Hits.FirstOrDefault(hit => hit.Entry.Id == id) : null;
            _answeredFor = answer.UsedAi ? question : null;
            Show(question, answer.Result, best);
            Explanation = answer.Explanation;
            Notice = answer.Notice;
            IsUnsure = FitsBadly;
            if (answer.Result.NothingFits && !_assistant.IsReady && !_host.AiHintDismissed)
            {
                // Once is enough. It stays until the next question.
                ShowAiHint = true;
                _host.AiHintDismissed = true;
            }

            Selected ??= Best;
            HitsChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (OperationCanceledException)
        {
            // The user typed on or left.
        }
        catch (Exception e)
        {
            Log.Error("Spørgsmål", e);
            if (!token.IsCancellationRequested)
            {
                Notice = _assistant.IsReady ? Say(
                    "Claude kunne ikke svare. Her er det, din egen computer fandt.",
                    "Claude could not answer. Here is what your own computer found.") : WentWrong;
                IsUnsure = FitsBadly;
            }
        }
        finally
        {
            if (!token.IsCancellationRequested)
            {
                IsThinking = false;
            }
        }
    }

    private async Task SearchAtOnceAsync(string question, CancellationToken cancellationToken)
    {
        try
        {
            await SearchNowAsync(question, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            // A newer search has taken over.
        }
    }

    private void Show(string question, SearchResult result, SearchHit? best)
    {
        var chosen = Selected;
        var rest = best is null ? result.Hits : [.. result.Hits.Where(hit => hit.Entry.Id != best.Entry.Id)];
        var known = best is null ? null : Hits.FirstOrDefault(hit => hit.Id == best.Entry.Id);
        CollectionSync.Apply(Hits, rest, row => row.Id, hit => hit.Entry.Id, Create, (row, hit) => row.Update(hit));
        if (best is null)
        {
            Best = null;
        }
        else
        {
            known ??= Create(best);
            known.Update(best);
            Best = known;
        }

        Selected = chosen is not null && (ReferenceEquals(chosen, Best) || Hits.Contains(chosen)) ? chosen : null;
        _shownFor = question;
        Understood = Describe(result.Query);
        Summary = result.TotalMatches == 0 || _isPath ? ""
            : result.TotalMatches > result.Hits.Count ? Say(
                $"{OnScreen.Files(result.TotalMatches)}, de {OnScreen.Number(result.Hits.Count)} bedste vises",
                $"{OnScreen.Files(result.TotalMatches)}, the best {OnScreen.Number(result.Hits.Count)} are shown")
            : OnScreen.Files(result.TotalMatches);
        IsEmptyHanded = result.Hits.Count == 0;
        FitsBadly = result.NothingFits && best is null && !IsEmptyHanded;
        IsUnsure &= FitsBadly;
        OnPropertyChanged(nameof(UnsureText));
        OnPropertyChanged(nameof(CanAskClaude));
        OnPropertyChanged(nameof(SpokenHelp));
        HitsChanged?.Invoke(this, EventArgs.Empty);
    }

    private SearchHitViewModel Create(SearchHit hit) => new(hit, _host.FriendlyPath(hit.Entry.Directory));

    private void Clear()
    {
        Hits.Clear();
        Best = null;
        Selected = null;
        Explanation = null;
        Notice = null;
        Understood = null;
        Summary = "";
        IsEmptyHanded = false;
        FitsBadly = false;
        IsUnsure = false;
        ShowAiHint = false;
        _isPath = false;
        _shownFor = "";
        OnPropertyChanged(nameof(CanAskClaude));
        OnPropertyChanged(nameof(SpokenHelp));
    }

    private void CancelAsking()
    {
        Renew(ref _asking);
        IsThinking = false;
    }

    private void SetQuietly(string question)
    {
        _isRestoring = true;
        Question = question;
        _isRestoring = false;
    }

    private static void Renew(ref CancellationTokenSource source)
    {
        // Not disposed here: a search that is still running may hold on to the token.
        source.Cancel();
        source = new CancellationTokenSource();
    }

    private static string? Describe(SearchQuery query)
    {
        var parts = query.Groups.Select(group => group.Label).ToList();
        parts.AddRange(query.Kinds.Select(FileKinds.NameOf));
        parts.AddRange(query.Extensions.Select(extension => "." + extension));
        if (OnScreen.SizeRange(query.MinSize, query.MaxSize) is { } size)
        {
            parts.Add(size);
        }

        if (OnScreen.Period(query.FromUtc, query.ToUtc, DateTime.Now) is { } period)
        {
            parts.Add(period);
        }

        if (query.FolderHint is { Length: > 0 } folder)
        {
            parts.Add(Say($"i {folder}", $"in {folder}"));
        }

        var order = query.Sort switch
        {
            SortOrder.Newest => Say("nyeste først", "newest first"),
            SortOrder.Oldest => Say("ældste først", "oldest first"),
            SortOrder.Largest => Say("største først", "largest first"),
            SortOrder.Smallest => Say("mindste først", "smallest first"),
            _ => null,
        };
        if (order is not null)
        {
            parts.Add(order);
        }

        return parts.Count == 0 ? null : string.Join("  ·  ", parts);
    }
}
