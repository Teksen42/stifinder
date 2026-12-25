using System.ComponentModel;
using Stifinder.App.Files;
using Stifinder.App.Navigation;
using Stifinder.App.Platform;
using Stifinder.App.Text;
using Stifinder.Core.Model;

namespace Stifinder.App.ViewModels;

/// <summary>What can be done to a file or folder, wherever in the window it is shown. Errors become a message, never a crash.</summary>
internal sealed class ItemActions(
    IDesktopFiles files,
    IShellActions shell,
    IEditors editors,
    IFileClipboard clipboard,
    Action<Uri> browse,
    IWindowHost host)
{
    public IReadOnlyList<EditorInfo> Editors => editors.Installed;

    public IWindowHost Host => host;

    /// <summary>The last cut, so the rows can be dimmed until they are pasted.</summary>
    public IReadOnlySet<string> CutPaths { get; private set; } = new HashSet<string>();

    public event EventHandler? CutChanged;

    public Task OpenFileAsync(string path)
    {
        host.LetGoOfFiles();
        return TryAsync("Filen kunne ikke åbnes. Prøv igen om lidt.", () => shell.Open(path));
    }

    public Task OpenLinkAsync(Uri address) => TryAsync("Linket kunne ikke åbnes. Prøv igen om lidt.", () => browse(address));

    public Task OpenInEditorAsync(string editorId, string path) => TryAsync("Programmet kunne ikke åbnes. Prøv igen om lidt.", () => editors.Open(editorId, path));

    public Task OpenWithAsync(string path) => TryAsync("Listen over programmer kunne ikke vises. Prøv igen om lidt.", () => shell.OpenWith(path));

    public Task ShowInExplorerAsync(string path) => TryAsync("Windows' Stifinder kunne ikke åbnes. Prøv igen om lidt.", () => shell.ShowInExplorer(path));

    public Task OpenTerminalAsync(string folder) => TryAsync("Terminalen kunne ikke åbnes. Prøv igen om lidt.", () => shell.OpenTerminal(folder));

    public Task ShowPropertiesAsync(string path)
    {
        var owner = host.Handle;
        return TryAsync("Egenskaberne kunne ikke vises. Prøv igen om lidt.", () => shell.ShowProperties(path, owner));
    }

    public void CopyPaths(IReadOnlyList<string> paths)
    {
        if (Try("Stien blev ikke kopieret. Prøv igen om lidt.", () => clipboard.SetText(string.Join(Environment.NewLine, paths))))
        {
            host.Tell(paths.Count == 1 ? "Stien er kopieret" : $"{Danish.Number(paths.Count)} stier er kopieret");
        }
    }

    public void Copy(IReadOnlyList<string> paths) => ToClipboard(paths, cut: false);

    public void Cut(IReadOnlyList<string> paths)
    {
        // Whoever pastes them moves them, and that may be Windows' own Stifinder.
        host.LetGoOfFiles();
        ToClipboard(paths, cut: true);
    }

    public bool CanPaste()
    {
        try
        {
            return clipboard.Get() is not null;
        }
        catch (Exception e) when (IsExpected(e))
        {
            return false;
        }
    }

    public async Task<bool> PasteAsync(string folder)
    {
        ClipboardFiles? content = null;
        Try("Der blev ikke sat noget ind. Prøv igen om lidt.", () => content = clipboard.Get());
        if (content is null || content.Paths.Count == 0)
        {
            return false;
        }

        if (!await PutAsync(content.Paths, folder, move: content.IsCut))
        {
            return false;
        }

        if (content.IsCut)
        {
            Try("Filerne er flyttet. Windows husker dem stadig som klippet, så sæt dem ikke ind igen.", clipboard.Clear);
            SetCut([]);
        }

        return true;
    }

    /// <summary>Copies or moves into a folder. Windows shows its own progress and asks about names that are taken.</summary>
    public Task<bool> PutAsync(IReadOnlyList<string> paths, string folder, bool move)
    {
        var owner = host.Handle;
        var usable = paths.Where(path => !move || !SameFolder(Path.GetDirectoryName(path), folder)).ToList();
        if (usable.Count == 0)
        {
            return Task.FromResult(false);
        }

        if (usable.Any(path => IsInside(folder, path)))
        {
            host.Tell("En mappe kan ikke lægges ind i sig selv.");
            return Task.FromResult(false);
        }

        if (move)
        {
            host.LetGoOfFiles();
        }

        return TryAsync(move ? "Ikke alt blev flyttet. Kig i begge mapper, og prøv igen." : "Ikke alt blev kopieret. De filer, du kopierede fra, er ikke rørt.", () =>
        {
            if (move)
            {
                files.MoveInto(usable, folder, owner);
            }
            else
            {
                files.CopyInto(usable, folder, owner);
            }
        });
    }

    public Task<bool> RecycleAsync(IReadOnlyList<string> paths)
    {
        var owner = host.Handle;
        host.LetGoOfFiles();
        return TryAsync("Ikke alt kom i papirkurven. Kig i mappen, og prøv igen.", () => files.RecycleAll(paths, owner));
    }

    public async Task<string?> RenameAsync(string path, string newName)
    {
        string? renamed = null;
        host.LetGoOfFiles();
        await TryAsync("Navnet blev ikke ændret. Prøv igen om lidt.", () => renamed = files.Rename(path, newName));
        return renamed;
    }

    public async Task<string?> CreateFolderAsync(string parent)
    {
        string? created = null;
        await TryAsync("Mappen kunne ikke laves her. Prøv igen om lidt.", () => created = files.CreateFolder(parent));
        return created;
    }

    public void Tidy(string folder) => host.Go(Location.Tidy(folder));

    private void ToClipboard(IReadOnlyList<string> paths, bool cut)
    {
        if (paths.Count > 0 && Try(cut ? "Filerne blev ikke klippet. De er ikke rørt. Prøv igen om lidt." : "Filerne blev ikke kopieret. Prøv igen om lidt.", () => clipboard.Set(paths, cut)))
        {
            SetCut(cut ? paths : []);
        }
    }

    private void SetCut(IReadOnlyList<string> paths)
    {
        CutPaths = paths.ToHashSet(StringComparer.OrdinalIgnoreCase);
        CutChanged?.Invoke(this, EventArgs.Empty);
    }

    // The shell wants a single-threaded apartment, and its dialogs must not hold up the window.
    private async Task<bool> TryAsync(string otherwise, Action action)
    {
        try
        {
            await StaThread.RunAsync(action);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (Exception e)
        {
            Tell(otherwise, e);
            return false;
        }
    }

    private bool Try(string otherwise, Action action)
    {
        try
        {
            action();
            return true;
        }
        catch (Exception e)
        {
            Tell(otherwise, e);
            return false;
        }
    }

    /// <summary>The core writes these two for the user. The others come straight from Windows or .NET, often in English.</summary>
    private void Tell(string otherwise, Exception e)
    {
        Log.Error(otherwise, e);
        host.Tell(e is IOException or InvalidOperationException ? e.Message : otherwise);
    }

    private static bool IsExpected(Exception e) =>
        e is IOException or UnauthorizedAccessException or InvalidOperationException or Win32Exception or System.Runtime.InteropServices.ExternalException;

    private static bool SameFolder(string? a, string b) => a is not null && string.Equals(
        Path.TrimEndingDirectorySeparator(a), Path.TrimEndingDirectorySeparator(b), StringComparison.OrdinalIgnoreCase);

    private static bool IsInside(string folder, string path) =>
        (Path.TrimEndingDirectorySeparator(folder) + "\\").StartsWith(Path.TrimEndingDirectorySeparator(path) + "\\", StringComparison.OrdinalIgnoreCase);
}
