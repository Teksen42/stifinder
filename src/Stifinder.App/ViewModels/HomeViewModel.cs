using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Stifinder.App.Navigation;
using Stifinder.App.Text;
using Stifinder.Core.Model;
using Stifinder.Core.Settings;
using static Stifinder.Core.Text.Speech;

namespace Stifinder.App.ViewModels;

internal sealed class ProjectViewModel(ProjectInfo project, string folderText)
{
    public string Path => project.Path;

    public string Name => project.Name;

    public string FolderText => folderText;

    public string WhenText => OnScreen.When(project.LastChangedUtc);

    public string KindMark => project.Kind switch
    {
        ProjectKind.DotNet => "C#",
        ProjectKind.Java => "Java",
        ProjectKind.JavaScript => "JS",
        ProjectKind.Python => "Py",
        ProjectKind.Mobile => "App",
        _ => "</>",
    };

    public string SpokenName => Say($"Projekt {Name}, ændret {WhenText}", $"Project {Name}, changed {WhenText}");

    /// <summary>What a screen reader says about the row.</summary>
    public override string ToString() => SpokenName;
}

internal sealed class RecentFileViewModel(FileEntry entry, string folderText)
{
    public string Path => entry.Path;

    public string Name => entry.Name;

    public bool IsFolder => entry.IsFolder;

    public string FolderText => folderText;

    public string WhenText => OnScreen.When(entry.ModifiedUtc);

    public string SpokenName => Say($"{Name}, i {FolderText}, {WhenText}", $"{Name}, in {FolderText}, {WhenText}");

    /// <summary>What a screen reader says about the row.</summary>
    public override string ToString() => SpokenName;
}

internal sealed record QuickFolderViewModel(string Name, string Path)
{
    /// <summary>What a screen reader says about the row.</summary>
    public override string ToString() => Name;
}

/// <summary>The first thing the user sees: projects, the latest files and his own folders.</summary>
internal sealed partial class HomeViewModel : ObservableObject, IDisposable
{
    private const int ProjectCount = 6;
    private const int RecentCount = 8;
    private static readonly TimeSpan UpdatePause = TimeSpan.FromSeconds(1);
    private readonly IFileIndex _index;
    private readonly IProjects _projects;
    private readonly IWindowHost _host;
    private readonly Throttle _changes;
    private int _shownVersion = -1;

    public HomeViewModel(IFileIndex index, IProjects projects, IReadOnlyList<KnownFolder> folders, ItemActions actions, IWindowHost host)
    {
        _index = index;
        _projects = projects;
        _host = host;
        _changes = new(UpdatePause, () => _host.OnUiThread(UpdateFromIndex));
        Actions = actions;
        Folders = [.. folders.Select(folder => new QuickFolderViewModel(folder.Name, folder.Path))];
        _index.Changed += OnIndexChanged;
        UpdateIndexLine();
    }

    public static IReadOnlyList<string> Examples => [Say("find min ansættelseskontrakt", "find my employment contract"), Say("pdf'er fra sidste uge", "pdfs from last week")];

    public ItemActions Actions { get; }

    public IReadOnlyList<QuickFolderViewModel> Folders { get; }

    public ObservableCollection<ProjectViewModel> Projects { get; } = [];

    public ObservableCollection<RecentFileViewModel> RecentFiles { get; } = [];

    [ObservableProperty]
    public partial bool HasProjects { get; private set; }

    [ObservableProperty]
    public partial bool HasRecentFiles { get; private set; }

    /// <summary>"Læser 1.240 af 3.800 filer" while the index is being built, otherwise null.</summary>
    [ObservableProperty]
    public partial string? IndexLine { get; private set; }

    [ObservableProperty]
    public partial double IndexShare { get; private set; }

    public async Task LoadAsync()
    {
        var version = _index.Version;
        if (version == _shownVersion)
        {
            return;
        }

        _shownVersion = version;
        try
        {
            var (projects, files) = await Task.Run(() => (_projects.Recent(ProjectCount), Newest(_index.Snapshot())));
            CollectionSync.Apply(
                Projects, projects, row => (row.Path, row.WhenText), item => (item.Path, OnScreen.When(item.LastChangedUtc)),
                item => new ProjectViewModel(item, _host.FriendlyPath(Path.GetDirectoryName(item.Path) ?? item.Path)), (_, _) => { });
            CollectionSync.Apply(
                RecentFiles, files, row => (row.Path, row.WhenText), item => (item.Path, OnScreen.When(item.ModifiedUtc)),
                item => new RecentFileViewModel(item, _host.FriendlyPath(item.Directory)), (_, _) => { });
            HasProjects = Projects.Count > 0;
            HasRecentFiles = RecentFiles.Count > 0;
        }
        catch (Exception e)
        {
            Log.Error("Hjem", e);
        }
    }

    public void Dispose() => _index.Changed -= OnIndexChanged;

    /// <summary>The latest files the user has worked with. Code is left out: it is in the project cards.</summary>
    internal static IReadOnlyList<FileEntry> Newest(IReadOnlyList<FileEntry> all)
    {
        var newest = new PriorityQueue<FileEntry, DateTime>(RecentCount + 1);
        foreach (var entry in all)
        {
            if (entry.Kind is FileKind.Folder or FileKind.Code or FileKind.Other)
            {
                continue;
            }

            newest.Enqueue(entry, entry.ModifiedUtc);
            if (newest.Count > RecentCount)
            {
                newest.Dequeue();
            }
        }

        return [.. newest.UnorderedItems.Select(item => item.Element).OrderByDescending(entry => entry.ModifiedUtc)];
    }

    internal static string? Describe(IndexProgress progress) => progress switch
    {
        { IsRunning: false } => null,
        { ContentTotal: > 0 } when progress.ContentDone < progress.ContentTotal =>
            Say(
                $"Læser {OnScreen.Number(progress.ContentDone)} af {OnScreen.Files(progress.ContentTotal)}",
                $"Reading {OnScreen.Number(progress.ContentDone)} of {OnScreen.Files(progress.ContentTotal)}"),
        { FilesSeen: > 0 } => Say($"Kigger mapperne igennem, {OnScreen.Files(progress.FilesSeen)} indtil nu", $"Looking through the folders, {OnScreen.Files(progress.FilesSeen)} so far"),
        _ => Say("Kigger mapperne igennem", "Looking through the folders"),
    };

    [RelayCommand]
    private void OpenFile(RecentFileViewModel file) => _host.Open(file.Path);

    [RelayCommand]
    private void OpenProject(ProjectViewModel project) => _host.Go(Location.Folder(project.Path));

    [RelayCommand]
    private void OpenFolder(QuickFolderViewModel folder) => _host.Go(Location.Folder(folder.Path));

    private void OnIndexChanged(object? sender, EventArgs e) => _changes.Changed();

    private void UpdateFromIndex()
    {
        UpdateIndexLine();
        _ = LoadAsync();
    }

    private void UpdateIndexLine()
    {
        var progress = _index.Progress;
        IndexLine = Describe(progress);
        IndexShare = progress.ContentTotal > 0 ? (double)progress.ContentDone / progress.ContentTotal : 0;
    }
}
