using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Stifinder.App.Files;
using Stifinder.App.Navigation;
using Stifinder.App.Shell;
using Stifinder.App.Text;
using Stifinder.Core.Settings;

namespace Stifinder.App.ViewModels;

internal enum SidebarSection
{
    Top,
    Folders,
    Pinned,
    Drives,
    Bottom,
}

internal sealed partial class SidebarItem(SidebarSection section, string name, string glyph, Location location) : ObservableObject
{
    public SidebarSection Section => section;

    public string Name => name;

    public string Glyph => glyph;

    public Location Location => location;

    public bool IsPinned => section == SidebarSection.Pinned;

    /// <summary>The first item of a section has a little air above it.</summary>
    public bool StartsSection { get; init; }

    /// <summary>From 0 to 1 for a drive, otherwise null.</summary>
    public double? UsedShare { get; init; }

    public string? Detail { get; init; }

    [ObservableProperty]
    public partial bool IsActive { get; set; }

    /// <summary>What a screen reader says about the row.</summary>
    public override string ToString() => Name;
}

/// <summary>The places on the left. Folders dragged here are pinned; nothing is ever moved by dropping it here.</summary>
internal sealed partial class SidebarViewModel : ObservableObject
{
    private readonly IFolderSource _source;
    private readonly IReadOnlyList<KnownFolder> _folders;
    private readonly UiStateStore _state;
    private readonly IWindowHost _host;

    public SidebarViewModel(IFolderSource source, IReadOnlyList<KnownFolder> folders, UiStateStore state, IWindowHost host)
    {
        _source = source;
        _folders = folders;
        _state = state;
        _host = host;
    }

    public ObservableCollection<SidebarItem> Items { get; } = [];

    /// <summary>True while folders that can be pinned are dragged over the list.</summary>
    [ObservableProperty]
    public partial bool IsPinTarget { get; set; }

    /// <summary>Asks the drives and folders whether they are there. Slow for a sleeping disk, so it runs off the UI thread.</summary>
    public async Task LoadAsync(Location current)
    {
        var pinned = _state.Current.Pinned;
        var (drives, folders, pins) = await Task.Run(() => (
            _source.Drives(),
            _folders.Where(folder => _source.Look(folder.Path) == PathKind.Folder).ToList(),
            pinned.Where(path => _source.Look(path) == PathKind.Folder).ToList()));
        Items.Clear();
        Items.Add(new(SidebarSection.Top, "Hjem", Glyphs.Home, Location.Home));
        AddSection(folders.Select(folder => new SidebarItem(SidebarSection.Folders, folder.Name, GlyphFor(folder.Name), Location.Folder(folder.Path)) { StartsSection = folder == folders[0] }));
        AddSection(pins.Select(path => new SidebarItem(SidebarSection.Pinned, NameOf(path), Glyphs.Folder, Location.Folder(path)) { StartsSection = path == pins[0] }));
        AddSection(drives.Select(drive => new SidebarItem(SidebarSection.Drives, drive.Name, Glyphs.Drive, Location.Folder(drive.Path))
        {
            StartsSection = drive == drives[0],
            UsedShare = drive.TotalBytes > 0 ? 1 - ((double)drive.FreeBytes / drive.TotalBytes) : null,
            Detail = $"{Danish.Size(drive.FreeBytes)} fri",
        }));
        Items.Add(new(SidebarSection.Bottom, "Ryd op", Glyphs.Broom, Location.Tidy()) { StartsSection = true });
        Items.Add(new(SidebarSection.Bottom, "Indstillinger", Glyphs.Settings, Location.Settings));
        Mark(current);

        void AddSection(IEnumerable<SidebarItem> items)
        {
            foreach (var item in items)
            {
                Items.Add(item);
            }
        }
    }

    /// <summary>Marks the item the user is at, or the nearest one above the folder.</summary>
    public void Mark(Location current)
    {
        var best = Items
            .Where(item => Covers(item.Location, current))
            .OrderByDescending(item => item.Location.Path?.Length ?? 0)
            .FirstOrDefault();
        foreach (var item in Items)
        {
            item.IsActive = ReferenceEquals(item, best);
        }
    }

    public bool CanPin(IReadOnlyList<string> paths) =>
        paths.Count > 0 && paths.All(path => _source.Look(path) == PathKind.Folder) && paths.Any(path => !_state.Current.Pinned.Contains(path, StringComparer.OrdinalIgnoreCase));

    public Task PinAsync(IReadOnlyList<string> paths, Location current)
    {
        _state.Change(state => state with { Pinned = [.. state.Pinned.Concat(paths).Distinct(StringComparer.OrdinalIgnoreCase)] });
        return LoadAsync(current);
    }

    [RelayCommand]
    private void Open(SidebarItem item) => _host.Go(item.Location);

    [RelayCommand]
    private Task UnpinAsync(SidebarItem item)
    {
        _state.Change(state => state with { Pinned = [.. state.Pinned.Where(path => !string.Equals(path, item.Location.Path, StringComparison.OrdinalIgnoreCase))] });
        var current = Items.FirstOrDefault(other => other.IsActive && other != item)?.Location ?? Location.Home;
        return LoadAsync(current);
    }

    private static bool Covers(Location place, Location current)
    {
        if (place.Page != current.Page)
        {
            return false;
        }

        if (place.Page != Page.Folder)
        {
            return true;
        }

        var path = Path.TrimEndingDirectorySeparator(place.Path!);
        return string.Equals(place.Path, current.Path, StringComparison.OrdinalIgnoreCase)
            || current.Path!.StartsWith(path.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
    }

    private static string NameOf(string path) => Path.GetFileName(path) is { Length: > 0 } name ? name : path;

    private static string GlyphFor(string name) => name switch
    {
        "Skrivebord" => Glyphs.Desktop,
        "Overførsler" => Glyphs.Download,
        "Dokumenter" => Glyphs.Document,
        "Billeder" => Glyphs.Pictures,
        "OneDrive" => Glyphs.Cloud,
        "GitHub" => Glyphs.Code,
        _ => Glyphs.Folder,
    };
}
