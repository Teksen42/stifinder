using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Stifinder.App.Files;
using Stifinder.App.Navigation;
using Stifinder.App.Platform;
using Stifinder.App.Shell;
using Stifinder.Core.Model;
using static Stifinder.Core.Text.Speech;

namespace Stifinder.App.ViewModels;

/// <summary>The window: where the user is, the way back, the path field and the message at the bottom.</summary>
internal sealed partial class MainViewModel : ObservableObject, IWindowHost, IDisposable
{
    private readonly AppParts _parts;
    private readonly PathSearch _paths;
    private readonly Action<Action> _onUiThread;
    private readonly NavigationHistory _history = new();
    private bool _isNavigating;

    public MainViewModel(AppParts parts, IAppShell shell, Action<Action> onUiThread)
    {
        _parts = parts;
        _onUiThread = onUiThread;
        var services = parts.Services;
        Actions = new ItemActions(services.Files, services.Shell, services.Editors, parts.Clipboard, parts.Browse, this);
        _paths = new PathSearch(parts.Folders, services.Index.Snapshot);
        Search = new SearchViewModel(services.Search, services.Assistant, this, _paths);
        Folder = new FolderViewModel(parts.Folders, Actions, this)
        {
            ShowHidden = parts.State.Current.ShowHidden,
            Sort = new FolderSort(parts.State.Current.SortColumn, parts.State.Current.SortDescending),
        };
        Home = new HomeViewModel(services.Index, services.Projects, parts.KnownFolders, Actions, this);
        Tidy = new TidyViewModel(services.Tidy, services.Assistant, this);
        Settings = new SettingsViewModel(services, shell, this);
        Sidebar = new SidebarViewModel(parts.Folders, parts.KnownFolders, parts.State, this);
        Preview = new PreviewViewModel(Actions, this, parts.State);
        Search.PropertyChanged += OnSearchChanged;
        Folder.PropertyChanged += OnFolderViewChanged;
        Folder.SelectionChanged += OnChoiceChanged;
        Search.HitsChanged += OnChoiceChanged;
    }

    public ItemActions Actions { get; }

    public HomeViewModel Home { get; }

    public FolderViewModel Folder { get; }

    public SearchViewModel Search { get; }

    public TidyViewModel Tidy { get; }

    public SettingsViewModel Settings { get; }

    public SidebarViewModel Sidebar { get; }

    public PreviewViewModel Preview { get; }

    public ToastViewModel Toast { get; } = new();

    public IFileIcons Icons => _parts.Icons;

    public Location Current => _history.Current;

    [ObservableProperty]
    public partial Page Page { get; private set; } = Page.Home;

    [ObservableProperty]
    public partial string Title { get; private set; } = "Stifinder";

    [ObservableProperty]
    public partial IReadOnlyList<Crumb> Crumbs { get; private set; } = [];

    /// <summary>The steps above the first crumb, nearest first, for the menu behind "…".</summary>
    [ObservableProperty]
    public partial IReadOnlyList<Crumb> CrumbsAbove { get; private set; } = [];

    [ObservableProperty]
    public partial bool IsEditingPath { get; private set; }

    [ObservableProperty]
    public partial string PathInput { get; set; } = "";

    [ObservableProperty]
    public partial string? PathError { get; private set; }

    /// <summary>What the wrong path in the path field may have been meant as, the most likely first.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<SearchHit> PathGuesses { get; private set; } = [];

    public IntPtr Handle { get; set; }

    public bool AiHintDismissed
    {
        get => _parts.State.Current.AiHintDismissed;
        set => _parts.State.Change(state => state with { AiHintDismissed = value });
    }

    public bool IsTidyNoteClosed(string journalId) => _parts.State.Current.ClosedTidyNotes.Contains(journalId, StringComparer.Ordinal);

    public void CloseTidyNote(string journalId)
    {
        if (!IsTidyNoteClosed(journalId))
        {
            _parts.State.Change(state => state with { ClosedTidyNotes = [.. state.ClosedTidyNotes, journalId] });
        }
    }

    public async Task StartAsync(StartArguments arguments)
    {
        // Not waited for: it looks for files on the disk, and the window must not come later because of it.
        _ = Tidy.LookForInterruptedAsync();
        await Task.WhenAll(Sidebar.LoadAsync(Current), Home.LoadAsync());
        Start(arguments);
    }

    /// <summary>Says so when something is broken. Otherwise every search would just be empty, as if the files were gone.</summary>
    public async Task StartIndexAsync()
    {
        if (_parts.Services.Settings.AreLost)
        {
            Tell(Say(
                "Dine indstillinger kunne ikke læses og er sat tilbage. Se efter, hvilke mapper der er med.",
                "Your settings could not be read and have been reset. Check which folders are included."), Say("Se efter", "Check"), () => Go(Location.Settings));
        }

        try
        {
            await Task.Run(() => _parts.Services.Index.StartAsync());
        }
        catch (Exception e)
        {
            Log.Error("Indekset", e);
            Tell(Say(
                "Søgningen kunne ikke starte. Se efter, om disken er fuld, og åbn Stifinder igen.",
                "The search could not start. Check whether the disk is full, and open Stifinder again."));
        }
    }

    /// <summary>What a start asks for, also when a second start hands its arguments over.</summary>
    public void Start(StartArguments arguments)
    {
        switch (arguments.Mode)
        {
            case StartMode.Window when arguments.Path is { } path:
                Open(path);
                break;
            case StartMode.ShowItem when arguments.Path is { } path:
                Go(PathText.Parent(path) is { } parent ? Location.Folder(parent, path) : Location.Folder(path));
                break;
            case StartMode.Tidy when arguments.Path is { } path:
                Go(Location.Tidy(path));
                break;
        }
    }

    public void Go(Location location)
    {
        Remember();
        _history.Go(location);
        Arrive();
    }

    public void Open(string path) => _ = OpenAsync(path);

    public void LetGoOfFiles() => Preview.Release();

    private async Task OpenAsync(string path)
    {
        Preview.CloseQuick();

        // A network drive that is not there can take half a minute to say so.
        switch (await Task.Run(() => _parts.Folders.Look(path)))
        {
            case PathKind.Folder:
                Go(Location.Folder(path));
                break;
            case PathKind.File:
                await Actions.OpenFileAsync(path);
                break;
            default:
                Tell(Say($"“{Path.GetFileName(path)}” findes ikke længere.", $"“{Path.GetFileName(path)}” no longer exists."));
                break;
        }
    }

    public void Tell(string message, string? actionText = null, Action? action = null) =>
        OnUiThread(() => Toast.Show(message, actionText, action));

    public void OnUiThread(Action action) => _onUiThread(action);

    public string FriendlyPath(string path) => PathText.Friendly(path, _parts.KnownFolders);

    /// <summary>Esc: closes the nearest thing first.</summary>
    public void Escape()
    {
        if (Preview.IsQuickOpen)
        {
            Preview.CloseQuick();
        }
        else if (IsEditingPath)
        {
            IsEditingPath = false;
        }
        else if (Page == Page.Search || Search.Question.Length > 0)
        {
            Search.Question = "";
        }
    }

    public void Dispose()
    {
        Search.PropertyChanged -= OnSearchChanged;
        Folder.PropertyChanged -= OnFolderViewChanged;
        Folder.SelectionChanged -= OnChoiceChanged;
        Search.HitsChanged -= OnChoiceChanged;
        Search.Dispose();
        Folder.Dispose();
        Home.Dispose();
        Tidy.Dispose();
        Settings.Dispose();
        Toast.Dispose();
    }

    private bool CanGoBack => _history.CanGoBack;

    private bool CanGoForward => _history.CanGoForward;

    private bool CanGoUp => Page == Page.Folder && Current.Path is { } path && PathText.Parent(path) is not null;

    [RelayCommand(CanExecute = nameof(CanGoBack))]
    private void Back()
    {
        Remember();
        if (_history.Back() is not null)
        {
            Arrive();
        }
    }

    [RelayCommand(CanExecute = nameof(CanGoForward))]
    private void Forward()
    {
        Remember();
        if (_history.Forward() is not null)
        {
            Arrive();
        }
    }

    /// <summary>One folder up, with the folder the user came from marked.</summary>
    [RelayCommand(CanExecute = nameof(CanGoUp))]
    private void Up()
    {
        var from = Current.Path!;
        Go(Location.Folder(PathText.Parent(from)!, from));
    }

    [RelayCommand]
    private void GoHome() => Go(Location.Home);

    [RelayCommand]
    private void OpenCrumb(Crumb crumb)
    {
        // The step just below the crumb is the one to mark, as with "up".
        var below = Crumbs.Concat(CrumbsAbove).FirstOrDefault(other => string.Equals(PathText.Parent(other.Path), crumb.Path, StringComparison.OrdinalIgnoreCase));
        Go(Location.Folder(crumb.Path, below?.Path));
    }

    [RelayCommand]
    private void EditPath()
    {
        PathInput = Current.Path ?? "";
        PathError = null;
        if (Page != Page.Folder)
        {
            Go(Location.Folder(_parts.KnownFolders is [var first, ..] ? first.Path : Path.GetPathRoot(Environment.SystemDirectory)!));
            PathInput = Current.Path ?? "";
        }

        IsEditingPath = true;
    }

    [RelayCommand]
    private async Task CommitPathAsync()
    {
        var (text, current) = (PathInput, Current.Path);
        var target = await Task.Run(() => PathText.Resolve(text, current, _parts.Folders.Look));
        if (target.Folder is null)
        {
            PathError = target.Error;
            PathGuesses = [];
            var guesses = target.Missing is { } missing ? await Task.Run(() => _paths.Near(missing)) : [];
            if (IsEditingPath && PathInput == text)
            {
                PathGuesses = guesses;
            }

            return;
        }

        IsEditingPath = false;
        Go(Location.Folder(target.Folder, target.Select));
    }

    [RelayCommand]
    private void TakePathGuess(SearchHit guess)
    {
        IsEditingPath = false;
        Go(guess.Entry.IsFolder ? Location.Folder(guess.Entry.Path) : Location.Folder(guess.Entry.Directory, guess.Entry.Path));
    }

    [RelayCommand]
    private void CancelPath() => IsEditingPath = false;

    [RelayCommand]
    private void TidyHere()
    {
        if (Page == Page.Folder && Current.Path is { } path)
        {
            Go(Location.Tidy(path));
        }
    }

    [RelayCommand]
    private void OpenHereIn(string editorId)
    {
        if (Current.Path is { } path)
        {
            _ = Actions.OpenInEditorAsync(editorId, path);
        }
    }

    partial void OnPathInputChanged(string value) => PathError = null;

    private void Remember()
    {
        if (Current.Page == Page.Folder)
        {
            _history.RememberSelection(Folder.Selection is [var first, ..] ? first.Path : null);
        }
    }

    private void Arrive()
    {
        var place = Current;
        _isNavigating = true;
        try
        {
            IsEditingPath = false;
            if (place.Page == Page.Search)
            {
                Search.Return(place.Question!);
            }
            else if (Page == Page.Search || Search.Question.Length > 0)
            {
                Search.Leave();
            }

            if (place.Page != Page.Folder)
            {
                Folder.Close();
            }

            switch (place.Page)
            {
                case Page.Folder:
                    ShowCrumbs(place.Path!);
                    _ = Folder.OpenAsync(place.Path!, place.Select);
                    break;
                case Page.Home:
                    _ = Home.LoadAsync();
                    _ = Tidy.LookForInterruptedAsync();
                    break;
                case Page.Tidy:
                    _ = Tidy.OpenAsync(place.Path);
                    break;
                case Page.Settings:
                    Settings.Load();
                    break;
            }

            ShowPage(place);
        }
        finally
        {
            _isNavigating = false;
        }
    }

    private void ShowPage(Location place)
    {
        Page = place.Page;
        ShowInPreview();
        Sidebar.Mark(place);
        Title = place.Page switch
        {
            Page.Folder => $"{Crumbs[^1].Name} - Stifinder",
            Page.Search => $"{place.Question} - Stifinder",
            Page.Tidy => Say("Ryd op - Stifinder", "Tidy up - Stifinder"),
            Page.Settings => Say("Indstillinger - Stifinder", "Settings - Stifinder"),
            _ => "Stifinder",
        };
        BackCommand.NotifyCanExecuteChanged();
        ForwardCommand.NotifyCanExecuteChanged();
        UpCommand.NotifyCanExecuteChanged();
    }

    private void OnChoiceChanged(object? sender, EventArgs e) => ShowInPreview();

    private void ShowInPreview()
    {
        switch (Page)
        {
            case Page.Folder when Folder.Selection is [var only]:
                Preview.Show(new(only.Item, Crumbs is [] ? "" : Crumbs[^1].Name), null, isPicked: true);
                break;
            case Page.Folder when Folder.Selection.Count > 1:
                Preview.Show(null, Folder.StatusText, isPicked: false);
                break;
            case Page.Folder when Folder is { Folder: { } path, Error: null } && Crumbs.Count > 0:
                Preview.Show(new(path, Crumbs[^1].Name, IsFolder: true, FriendlyPath(PathText.Parent(path) ?? path), Say("Mappe", "Folder"), Folder.StatusText, ""), null, isPicked: false);
                break;
            case Page.Search when (Search.Selected ?? Search.Best ?? (Search.FitsBadly ? null : Search.Hits.FirstOrDefault())) is { } hit:
                Preview.Show(new(hit.Hit.Entry, hit.FolderText), null, Search.IsPicked);
                break;
            case Page.Search when Search.Hits.Count > 0:
                Preview.Show(null, Say("Vælg en fil for at se den her", "Choose a file to see it here"), isPicked: false);
                break;
            case Page.Folder or Page.Search:
                Preview.Show(null, null, isPicked: false);
                break;
            default:
                Preview.Leave();
                break;
        }
    }

    private void ShowCrumbs(string path)
    {
        var all = PathText.Crumbs(path, _parts.KnownFolders);
        Crumbs = [.. all.Where(crumb => !crumb.IsAbove)];
        CrumbsAbove = [.. all.Where(crumb => crumb.IsAbove).Reverse()];
    }

    private void OnSearchChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(SearchViewModel.Question) || _isNavigating)
        {
            return;
        }

        if (!string.IsNullOrWhiteSpace(Search.Question))
        {
            if (Page != Page.Search)
            {
                Remember();
                Folder.Close();
            }

            _history.Go(Location.Search(Search.Question));
            ShowPage(Current);
        }
        else if (Page == Page.Search)
        {
            if (_history.Back() is null)
            {
                _history.Go(Location.Home);
            }

            Arrive();
        }
    }

    private void OnFolderViewChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(FolderViewModel.Sort) or nameof(FolderViewModel.ShowHidden))
        {
            _parts.State.Change(state => state with
            {
                SortColumn = Folder.Sort.Column,
                SortDescending = Folder.Sort.Descending,
                ShowHidden = Folder.ShowHidden,
            });
        }
    }
}
