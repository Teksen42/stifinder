using System.ComponentModel;
using Stifinder.App.Files;
using Stifinder.App.Navigation;
using Stifinder.App.Platform;
using Stifinder.App.Text;
using Stifinder.Core.Model;
using static Stifinder.Core.Text.Speech;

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
        return TryAsync(Say("Filen kunne ikke åbnes. Prøv igen om lidt.", "The file could not be opened. Try again in a moment."), () => shell.Open(path));
    }

    public Task OpenLinkAsync(Uri address) => TryAsync(Say("Linket kunne ikke åbnes. Prøv igen om lidt.", "The link could not be opened. Try again in a moment."), () => browse(address));

    public Task OpenInEditorAsync(string editorId, string path) => TryAsync(Say(
        "Programmet kunne ikke åbnes. Prøv igen om lidt.",
        "The program could not be opened. Try again in a moment."), () => editors.Open(editorId, path));

    public Task OpenWithAsync(string path) => TryAsync(Say(
        "Listen over programmer kunne ikke vises. Prøv igen om lidt.",
        "The list of programs could not be shown. Try again in a moment."), () => shell.OpenWith(path));

    public Task ShowInExplorerAsync(string path) => TryAsync(Say(
        "Windows' Stifinder kunne ikke åbnes. Prøv igen om lidt.",
        "File Explorer could not be opened. Try again in a moment."), () => shell.ShowInExplorer(path));

    public Task OpenTerminalAsync(string folder) => TryAsync(Say(
        "Terminalen kunne ikke åbnes. Prøv igen om lidt.",
        "The terminal could not be opened. Try again in a moment."), () => shell.OpenTerminal(folder));

    public Task ShowPropertiesAsync(string path)
    {
        var owner = host.Handle;
        return TryAsync(Say("Egenskaberne kunne ikke vises. Prøv igen om lidt.", "The properties could not be shown. Try again in a moment."), () => shell.ShowProperties(path, owner));
    }

    public void CopyPaths(IReadOnlyList<string> paths)
    {
        if (Try(Say("Stien blev ikke kopieret. Prøv igen om lidt.", "The path was not copied. Try again in a moment."), () => clipboard.SetText(string.Join(Environment.NewLine, paths))))
        {
            host.Tell(paths.Count == 1 ? Say("Stien er kopieret", "The path is copied") : Say($"{OnScreen.Number(paths.Count)} stier er kopieret", $"{OnScreen.Number(paths.Count)} paths are copied"));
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
        Try(Say("Der blev ikke sat noget ind. Prøv igen om lidt.", "Nothing was pasted. Try again in a moment."), () => content = clipboard.Get());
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
            Try(Say(
                "Filerne er flyttet. Windows husker dem stadig som klippet, så sæt dem ikke ind igen.",
                "The files are moved. Windows still remembers them as cut, so do not paste them again."), clipboard.Clear);
            SetCut([]);
        }

        return true;
    }

    /// <summary>Copies or moves into a folder. Windows shows its own progress and asks about names that are taken.</summary>
    public Task<bool> PutAsync(IReadOnlyList<string> paths, string folder, bool move)
    {
        var owner = host.Handle;
        var usable = paths.Where(path => !move || !PathText.SamePath(Path.GetDirectoryName(path), folder)).ToList();
        if (usable.Count == 0)
        {
            return Task.FromResult(false);
        }

        if (usable.Any(path => IsInside(folder, path)))
        {
            host.Tell(Say("En mappe kan ikke lægges ind i sig selv.", "A folder cannot be put into itself."));
            return Task.FromResult(false);
        }

        if (move)
        {
            host.LetGoOfFiles();
        }

        return TryAsync(move ? Say(
            "Ikke alt blev flyttet. Kig i begge mapper, og prøv igen.",
            "Not everything was moved. Look in both folders and try again.") : Say(
            "Ikke alt blev kopieret. De filer, du kopierede fra, er ikke rørt.",
            "Not everything was copied. The files you copied from have not been touched."), () =>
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
        return TryAsync(Say(
            "Ikke alt kom i papirkurven. Kig i mappen, og prøv igen.",
            "Not everything reached the Recycle Bin. Look in the folder and try again."), () => files.RecycleAll(paths, owner));
    }

    public async Task<string?> RenameAsync(string path, string newName)
    {
        string? renamed = null;
        host.LetGoOfFiles();
        await TryAsync(Say("Navnet blev ikke ændret. Prøv igen om lidt.", "The name was not changed. Try again in a moment."), () => renamed = files.Rename(path, newName));
        return renamed;
    }

    public async Task<string?> CreateFolderAsync(string parent)
    {
        string? created = null;
        await TryAsync(Say("Mappen kunne ikke laves her. Prøv igen om lidt.", "The folder could not be made here. Try again in a moment."), () => created = files.CreateFolder(parent));
        return created;
    }

    public void Tidy(string folder) => host.Go(Location.Tidy(folder));

    private void ToClipboard(IReadOnlyList<string> paths, bool cut)
    {
        if (paths.Count > 0 && Try(cut ? Say(
            "Filerne blev ikke klippet. De er ikke rørt. Prøv igen om lidt.",
            "The files were not cut. They have not been touched. Try again in a moment.") : Say(
            "Filerne blev ikke kopieret. Prøv igen om lidt.",
            "The files were not copied. Try again in a moment."), () => clipboard.Set(paths, cut)))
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

    private static bool IsInside(string folder, string path) =>
        (Path.TrimEndingDirectorySeparator(folder) + "\\").StartsWith(Path.TrimEndingDirectorySeparator(path) + "\\", StringComparison.OrdinalIgnoreCase);
}
