using Stifinder.App.Text;
using Stifinder.Core.Model;

namespace Stifinder.App.ViewModels;

/// <summary>What was right-clicked.</summary>
internal sealed record MenuTarget(string Path, bool IsFolder);

/// <summary>Builds the right-click menus. The editors come right after "Åbn", because that is what they are used for most.</summary>
internal static class ItemMenu
{
    /// <param name="folder">The folder view the items are in, or null for a search hit or a card, where they cannot be renamed or cut.</param>
    public static IReadOnlyList<MenuEntry> ForItems(IReadOnlyList<MenuTarget> items, ItemActions actions, FolderViewModel? folder = null)
    {
        if (items.Count == 0)
        {
            return folder?.Folder is null ? [] : ForEmptySpace(folder);
        }

        var only = items.Count == 1 ? items[0] : null;
        var paths = items.Select(item => item.Path).ToList();
        var menu = new List<MenuEntry>();
        if (folder is not null)
        {
            menu.Add(new("Åbn", only?.IsFolder == true ? Glyphs.OpenFolder : Glyphs.OpenFile, () => folder.OpenSelectedCommand.Execute(null), "Enter"));
        }
        else if (only is not null)
        {
            menu.Add(new("Åbn", only.IsFolder ? Glyphs.OpenFolder : Glyphs.OpenFile, () => actions.Host.Open(only.Path), "Enter"));
        }

        if (only is not null)
        {
            menu.AddRange(Editors(only.Path, only.IsFolder, actions));
            if (!only.IsFolder)
            {
                menu.Add(new("Åbn med", Glyphs.OpenWith, () => _ = actions.OpenWithAsync(only.Path)));
            }

            menu.Add(MenuEntry.Separator);
            if (folder is null)
            {
                menu.Add(new("Vis i mappe", Glyphs.Folder, () => actions.Host.Go(Navigation.Location.Folder(Path.GetDirectoryName(only.Path) ?? only.Path, only.Path)), "Ctrl+Enter"));
            }

            menu.Add(new("Vis i Windows' Stifinder", Glyphs.Folder, () => _ = actions.ShowInExplorerAsync(only.Path)));
            menu.Add(new("Terminal her", Glyphs.Terminal, () => _ = actions.OpenTerminalAsync(only.IsFolder ? only.Path : Path.GetDirectoryName(only.Path)!)));
        }

        menu.Add(new(only is null ? "Kopiér stier" : "Kopiér sti", Glyphs.CopyPath, () => actions.CopyPaths(paths), folder is null ? null : "Ctrl+Shift+C"));
        menu.Add(MenuEntry.Separator);
        if (folder is not null)
        {
            menu.Add(new("Klip", Glyphs.Cut, () => folder.CutCommand.Execute(null), "Ctrl+X"));
            menu.Add(new("Kopiér", Glyphs.Copy, () => folder.CopyCommand.Execute(null), "Ctrl+C"));
            if (only?.IsFolder == true)
            {
                menu.Add(new("Sæt ind i mappen", Glyphs.Paste, () => _ = actions.PasteAsync(only.Path)) { IsEnabled = actions.CanPaste() });
            }

            if (only is not null)
            {
                menu.Add(new("Omdøb", Glyphs.Rename, () => folder.RenameCommand.Execute(null), "F2"));
            }
        }
        else
        {
            menu.Add(new("Kopiér", Glyphs.Copy, () => actions.Copy(paths)));
        }

        if (only?.IsFolder == true)
        {
            menu.Add(new("Ryd op her", Glyphs.Broom, () => actions.Tidy(only.Path)));
        }

        menu.Add(MenuEntry.Separator);
        if (folder is not null)
        {
            menu.Add(new("Flyt til papirkurven", Glyphs.Bin, () => folder.RecycleCommand.Execute(null), "Delete"));
        }

        if (only is not null)
        {
            menu.Add(new("Egenskaber", Glyphs.Properties, () => _ = actions.ShowPropertiesAsync(only.Path)));
        }

        return Tidied(menu);
    }

    public static IReadOnlyList<MenuEntry> ForEmptySpace(FolderViewModel folder)
    {
        var path = folder.Folder!;
        var actions = folder.Actions;
        return Tidied(
        [
            .. Editors(path, isFolder: true, actions),
            new("Terminal her", Glyphs.Terminal, () => _ = actions.OpenTerminalAsync(path)),
            MenuEntry.Separator,
            new("Ny mappe", Glyphs.NewFolder, () => folder.NewFolderCommand.Execute(null), "Ctrl+Shift+N"),
            new("Sæt ind", Glyphs.Paste, () => folder.PasteCommand.Execute(null), "Ctrl+V") { IsEnabled = actions.CanPaste() },
            new("Ryd op her", Glyphs.Broom, () => actions.Tidy(path)),
            MenuEntry.Separator,
            new("Opdater", Glyphs.Refresh, () => folder.RefreshCommand.Execute(null), "F5"),
            new("Vis skjulte filer", Glyphs.Eye, () => folder.ShowHidden = !folder.ShowHidden, "Ctrl+H") { IsChecked = folder.ShowHidden },
            MenuEntry.Separator,
            new("Vis i Windows' Stifinder", Glyphs.Folder, () => _ = actions.ShowInExplorerAsync(path)),
            new("Kopiér sti", Glyphs.CopyPath, () => actions.CopyPaths([path])),
            new("Egenskaber", Glyphs.Properties, () => _ = actions.ShowPropertiesAsync(path)),
        ]);
    }

    private static IEnumerable<MenuEntry> Editors(string path, bool isFolder, ItemActions actions) => actions.Editors.Where(editor => isFolder || !editor.WantsFolder).Select(editor =>
        new MenuEntry($"Åbn i {ShortName(editor)}", Glyphs.Code, () => _ = actions.OpenInEditorAsync(editor.Id, path), EditorId: editor.Id));

    public static string ShortName(EditorInfo editor) => editor.Id switch
    {
        IEditors.VsCode => "VS Code",
        IEditors.IntelliJ => "IntelliJ",
        _ => editor.Name,
    };

    /// <summary>No separator first, last or twice in a row.</summary>
    private static List<MenuEntry> Tidied(IEnumerable<MenuEntry> entries)
    {
        var result = new List<MenuEntry>();
        foreach (var entry in entries)
        {
            if (!entry.IsSeparator || (result.Count > 0 && !result[^1].IsSeparator))
            {
                result.Add(entry);
            }
        }

        if (result.Count > 0 && result[^1].IsSeparator)
        {
            result.RemoveAt(result.Count - 1);
        }

        return result;
    }
}
