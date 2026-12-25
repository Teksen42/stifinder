using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Stifinder.App.Files;
using Stifinder.App.Navigation;
using Stifinder.App.Text;
using static Stifinder.Core.Text.Speech;

namespace Stifinder.App.ViewModels;

/// <summary>One folder: its items, sorting, selection, and what the user does to them.</summary>
internal sealed partial class FolderViewModel : ObservableObject, IDisposable
{
    /// <summary>With more changes than this at once, a new list is faster than changing the old one step by step.</summary>
    private const int ManyChanges = 200;

    /// <summary>A download changes its file many times a second.</summary>
    private static readonly TimeSpan UpdatePause = TimeSpan.FromMilliseconds(250);
    private readonly IFolderSource _source;
    private readonly ItemActions _actions;
    private readonly IWindowHost _host;
    private readonly Throttle _changes;
    private CancellationTokenSource _reading = new();
    private IDisposable? _watch;
    private IReadOnlyList<FolderItem> _all = [];

    public FolderViewModel(IFolderSource source, ItemActions actions, IWindowHost host)
    {
        _source = source;
        _actions = actions;
        _host = host;
        _changes = new(UpdatePause, () => _host.OnUiThread(UpdateFromDisk));
        _actions.CutChanged += OnCutChanged;
    }

    /// <summary>Raised when the view should mark an item and scroll to it.</summary>
    public event EventHandler<SelectionRequest>? SelectionRequested;

    /// <summary>Raised when other rows are chosen, and when the chosen ones may have changed.</summary>
    public event EventHandler? SelectionChanged;

    [ObservableProperty]
    public partial string? Folder { get; private set; }

    [ObservableProperty]
    public partial ObservableCollection<FolderItemViewModel> Items { get; private set; } = [];

    [ObservableProperty]
    public partial FolderSort Sort { get; set; } = FolderSort.Default;

    [ObservableProperty]
    public partial bool ShowHidden { get; set; }

    [ObservableProperty]
    public partial bool IsLoading { get; private set; }

    [ObservableProperty]
    public partial bool IsEmpty { get; private set; }

    [ObservableProperty]
    public partial string? Error { get; private set; }

    [ObservableProperty]
    public partial string StatusText { get; private set; } = "";

    public IReadOnlyList<FolderItemViewModel> Selection { get; private set; } = [];

    public ItemActions Actions => _actions;

    /// <summary>Completes when the folder is shown.</summary>
    public Task Idle { get; private set; } = Task.CompletedTask;

    public Task OpenAsync(string folder, string? select = null)
    {
        StopWatching();
        Folder = folder;
        Error = null;
        Selection = []; // the rows are from the folder before
        return Idle = LoadAsync(folder, select);
    }

    /// <summary>Stops watching when the folder is no longer on screen.</summary>
    public void Close()
    {
        StopWatching();
        _reading.Cancel();
    }

    public void SetSelection(IReadOnlyList<FolderItemViewModel> selection)
    {
        Selection = selection;
        UpdateStatus();
        OpenSelectedCommand.NotifyCanExecuteChanged();
        RenameCommand.NotifyCanExecuteChanged();
        RecycleCommand.NotifyCanExecuteChanged();
        CopyCommand.NotifyCanExecuteChanged();
        CutCommand.NotifyCanExecuteChanged();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Reads the folder again and changes only the rows that differ.</summary>
    [RelayCommand]
    public Task RefreshAsync() => Folder is null ? Task.CompletedTask : Idle = UpdateAsync(Folder, select: null);

    [RelayCommand]
    public void SortBy(SortColumn column) => Sort = Sort.Click(column);

    /// <summary>Ends the rename in place. An empty or unchanged name changes nothing.</summary>
    public async Task CommitRenameAsync(FolderItemViewModel row)
    {
        if (!row.IsRenaming)
        {
            return;
        }

        row.IsRenaming = false;
        var name = row.NewName.Trim();
        if (name.Length == 0 || name == row.Name)
        {
            return;
        }

        var folder = Folder;
        if (await _actions.RenameAsync(row.Path, name) is { } renamed && folder == Folder)
        {
            await (Idle = UpdateAsync(folder!, renamed));
        }
    }

    public static void CancelRename(FolderItemViewModel row) => row.IsRenaming = false;

    /// <summary>Files dropped on the list or on one of its folders.</summary>
    public async Task DropAsync(IReadOnlyList<string> paths, string targetFolder, bool move)
    {
        if (await _actions.PutAsync(paths, targetFolder, move))
        {
            await RefreshAsync();
        }
    }

    public void Dispose()
    {
        _actions.CutChanged -= OnCutChanged;
        StopWatching();
        _reading.Cancel();
        _reading.Dispose();
    }

    partial void OnSortChanged(FolderSort value) => Rebuild();

    partial void OnShowHiddenChanged(bool value) => Rebuild();

    private bool HasSelection() => Selection.Count > 0;

    private bool HasOneSelected() => Selection.Count == 1;

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void OpenSelected()
    {
        // One folder opens here. Several files open in their programs, but not fifty by accident.
        if (Selection is [var only])
        {
            _host.Open(only.Path);
            return;
        }

        var files = Selection.Where(item => !item.IsFolder).ToList();
        if (files.Count > 10)
        {
            _host.Tell(Say($"{OnScreen.Files(files.Count)} er for mange at åbne på én gang. Vælg færre.", $"{OnScreen.Files(files.Count)} are too many to open at once. Choose fewer."));
            return;
        }

        foreach (var file in files)
        {
            _host.Open(file.Path);
        }
    }

    [RelayCommand(CanExecute = nameof(HasOneSelected))]
    private void Rename()
    {
        var row = Selection[0];
        row.NewName = row.Name;
        row.IsRenaming = true;
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private async Task RecycleAsync()
    {
        var place = Items.IndexOf(Selection[0]);
        if (await _actions.RecycleAsync(SelectedPaths()))
        {
            await RefreshAsync();

            // The keyboard goes on from the next row. It is not marked, so Delete twice does not take one more.
            var next = Items.Count == 0 ? null : Items[Math.Clamp(place, 0, Items.Count - 1)];
            SelectionRequested?.Invoke(this, new SelectionRequest([], Focus: true, next));
        }
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void Copy() => _actions.Copy(SelectedPaths());

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void Cut() => _actions.Cut(SelectedPaths());

    [RelayCommand]
    private async Task PasteAsync()
    {
        if (Folder is not null && await _actions.PasteAsync(Folder))
        {
            await RefreshAsync();
        }
    }

    [RelayCommand]
    private async Task NewFolderAsync()
    {
        if (Folder is not { } folder || await _actions.CreateFolderAsync(folder) is not { } created || folder != Folder)
        {
            return;
        }

        await (Idle = UpdateAsync(folder, created));
        if (Items.FirstOrDefault(item => PathText.SamePath(item.Path, created)) is { } row)
        {
            row.NewName = row.Name;
            row.IsRenaming = true;
        }
    }

    private string[] SelectedPaths() => [.. Selection.Select(item => item.Path)];

    private async Task LoadAsync(string folder, string? select)
    {
        var token = Renew();
        var reading = ReadAsync(folder, token);

        // Most folders are there at once. Only a slow one gets an empty list and a word about it.
        if (await Task.WhenAny(reading, Task.Delay(180, CancellationToken.None)) != reading && !token.IsCancellationRequested)
        {
            Items = [];
            StatusText = "";
            IsEmpty = false;
            IsLoading = true;
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }

        try
        {
            var (all, shown) = await reading;
            token.ThrowIfCancellationRequested();
            _all = all;
            Replace(shown);
            _watch = _source.Watch(folder, _changes.Changed);
            SelectionRequested?.Invoke(this, new SelectionRequest(select is null ? [] : Find([select]), Focus: true));
        }
        catch (OperationCanceledException)
        {
            // The user has gone on to another folder.
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            ShowError(e, token);
        }
        finally
        {
            if (!token.IsCancellationRequested)
            {
                IsLoading = false;
            }
        }
    }

    private async Task UpdateAsync(string folder, string? select)
    {
        var token = Renew();
        try
        {
            var (all, shown) = await ReadAsync(folder, token);
            token.ThrowIfCancellationRequested();
            Error = null;
            _all = all;
            Sync(shown);
            _watch ??= _source.Watch(folder, _changes.Changed);
            RequestSelection(select);
        }
        catch (OperationCanceledException)
        {
            // Replaced by a newer reading.
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            ShowError(e, token);
        }
    }

    private Task<(IReadOnlyList<FolderItem> All, IReadOnlyList<FolderItem> Shown)> ReadAsync(string folder, CancellationToken token)
    {
        var (sort, hidden) = (Sort, ShowHidden);
        return Task.Run(
            () =>
            {
                var all = _source.Read(folder, token);
                return (all, Arrange(all, sort, hidden));
            },
            token);
    }

    private static IReadOnlyList<FolderItem> Arrange(IReadOnlyList<FolderItem> all, FolderSort sort, bool showHidden) =>
        [.. all.Where(item => showHidden || !item.IsHidden).Order(sort)];

    /// <summary>New sorting or hidden files on or off: the same files in a new list, with the same ones marked.</summary>
    private void Rebuild()
    {
        if (Folder is null || Error is not null)
        {
            return;
        }

        var marked = SelectedPaths();
        Replace(Arrange(_all, Sort, ShowHidden));
        SelectionRequested?.Invoke(this, new SelectionRequest(Find(marked), Focus: false));
    }

    private void Replace(IReadOnlyList<FolderItem> shown)
    {
        Items = new ObservableCollection<FolderItemViewModel>(shown.Select(Create));
        SetSelection([]);
        IsEmpty = Items.Count == 0;
    }

    private void Sync(IReadOnlyList<FolderItem> shown)
    {
        var before = Items.Select(item => item.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var changes = shown.Count(item => !before.Contains(item.Path)) + Math.Max(0, before.Count - shown.Count);
        if (changes > ManyChanges)
        {
            var marked = SelectedPaths();
            Replace(shown);
            SelectionRequested?.Invoke(this, new SelectionRequest(Find(marked), Focus: false));
            return;
        }

        CollectionSync.Apply(
            Items, shown, row => row.Path, item => item.Path, Create, (row, item) => row.Update(item), StringComparer.Ordinal);
        IsEmpty = Items.Count == 0;
        UpdateStatus();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    private FolderItemViewModel Create(FolderItem item) => new(item, _actions.CutPaths.Contains(item.Path));

    private void RequestSelection(string? path)
    {
        if (path is not null && Find([path]) is { Count: > 0 } rows)
        {
            SelectionRequested?.Invoke(this, new SelectionRequest(rows, Focus: true));
        }
    }

    private List<FolderItemViewModel> Find(string[] paths)
    {
        var wanted = paths.Select(Path.TrimEndingDirectorySeparator).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return wanted.Count == 0 ? [] : [.. Items.Where(item => wanted.Contains(item.Path))];
    }

    private void ShowError(Exception e, CancellationToken token)
    {
        if (token.IsCancellationRequested)
        {
            return;
        }

        Log.Error("Mappe", e);
        _all = [];
        Items = [];
        SetSelection([]);
        IsEmpty = false;
        StatusText = "";
        Error = e switch
        {
            DirectoryNotFoundException => Say(
                "Mappen findes ikke længere. Den er måske flyttet eller har fået et andet navn.",
                "The folder no longer exists. It may have been moved or given another name."),
            UnauthorizedAccessException => Say("Windows giver dig ikke adgang til mappen.", "Windows does not give you access to the folder."),
            _ => Say("Mappen kunne ikke åbnes lige nu. Filerne i den er ikke rørt.", "The folder could not be opened right now. The files in it have not been touched."),
        };
    }

    private void UpdateStatus()
    {
        var selected = Say(
            $"{OnScreen.Number(Selection.Count)} af {OnScreen.Number(Items.Count)} valgt",
            $"{OnScreen.Number(Selection.Count)} of {OnScreen.Number(Items.Count)} selected");
        StatusText = Selection.Count == 0 ? OnScreen.Count(Items.Count, Say("element", "item"), Say("elementer", "items"))
            : Selection.All(item => item.IsFolder) ? selected
            : $"{selected}  ·  {OnScreen.Size(Selection.Sum(item => item.Item.Size))}";
    }

    private void UpdateFromDisk()
    {
        if (_watch is not null && !Items.Any(item => item.IsRenaming))
        {
            _ = RefreshAsync();
        }
    }

    private void OnCutChanged(object? sender, EventArgs e)
    {
        foreach (var item in Items)
        {
            item.IsCut = _actions.CutPaths.Contains(item.Path);
        }
    }

    private CancellationToken Renew()
    {
        _reading.Cancel();
        _reading = new CancellationTokenSource();
        return _reading.Token;
    }

    private void StopWatching()
    {
        _watch?.Dispose();
        _watch = null;
    }
}

/// <param name="Items">The rows to mark. None lets go of the marking.</param>
/// <param name="Focus">True when the keyboard focus should move as well.</param>
/// <param name="At">Where the keyboard focus goes when nothing is marked.</param>
internal sealed record SelectionRequest(IReadOnlyList<FolderItemViewModel> Items, bool Focus, FolderItemViewModel? At = null);
