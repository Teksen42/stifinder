using System.ComponentModel;
using System.Diagnostics;
using Stifinder.Core.Model;
using static Stifinder.Core.Text.Speech;

namespace Stifinder.Core.Windows;

/// <summary>Opens folders and files in VS Code, IntelliJ IDEA and Claude Code.</summary>
public sealed class Editors : IEditors
{
    // How long an answer is trusted. An editor installed or updated meanwhile turns up without a restart.
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(1);
    private readonly EditorPlaces _places;
    private readonly IReadOnlySet<string> _usersOwnFolders;
    private readonly IProcessStarter _starter;
    private readonly Func<DateTime> _utcNow;
    private readonly Lock _gate = new();
    private IReadOnlyList<EditorInfo>? _found;
    private DateTime _foundUtc;

    public Editors()
        : this(EditorPlaces.OnThisComputer(), ProjectMarkers.UsersOwnFolders(), new ProcessStarter(), () => DateTime.UtcNow)
    {
    }

    internal Editors(EditorPlaces places, IEnumerable<string> usersOwnFolders, IProcessStarter starter, Func<DateTime> utcNow)
    {
        _places = places;
        _usersOwnFolders = ProjectMarkers.AsSet(usersOwnFolders);
        _starter = starter;
        _utcNow = utcNow;
    }

    public IReadOnlyList<EditorInfo> Installed
    {
        get
        {
            lock (_gate)
            {
                var stale = _utcNow() - _foundUtc > Lifetime;
                return _found is null || stale || !_found.All(editor => File.Exists(editor.ExecutablePath)) ? Search() : _found;
            }
        }
    }

    public void Open(string editorId, string path)
    {
        ArgumentNullException.ThrowIfNull(editorId);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var editor = Find(editorId) ?? throw new InvalidOperationException(MissingMessage(editorId));
        var full = Path.GetFullPath(path);
        var info = editor.Id switch
        {
            // The address is the way in that Anthropic describes. The app itself asks before it uses the folder.
            IEditors.ClaudeApp => new("claude://code/new?folder=" + Uri.EscapeDataString(Folder(full))) { UseShellExecute = true },
            IEditors.ClaudeTerminal => InTerminal(editor.ExecutablePath, Folder(full)),
            _ => WithArguments(editor, full),
        };
        try
        {
            _starter.Start(info);
        }
        catch (Win32Exception e)
        {
            throw new InvalidOperationException(Say($"{editor.Name} kunne ikke startes. Prøv at åbne det fra Start.", $"{editor.Name} could not be started. Try to open it from Start."), e);
        }
    }

    private ProcessStartInfo WithArguments(EditorInfo editor, string path)
    {
        var info = new ProcessStartInfo(editor.ExecutablePath) { UseShellExecute = false };

        // Set when we are started from inside VS Code or another Electron app, and makes Code.exe run without a window.
        info.Environment.Remove("ELECTRON_RUN_AS_NODE");
        foreach (var argument in Arguments(editor.Id, path))
        {
            info.ArgumentList.Add(argument);
        }

        return info;
    }

    /// <summary>Claude is started with its whole path and without a shell, which would look for it in the folder first.</summary>
    private ProcessStartInfo InTerminal(string claude, string folder)
    {
        var info = _places.Terminal is { } terminal ? WindowsTerminal.At(terminal, folder, claude) : new(claude) { WorkingDirectory = folder };

        // Set when we are started from inside Claude Code, which will not start in itself.
        info.Environment.Remove("CLAUDECODE");
        return info;
    }

    private string Folder(string path) =>
        Directory.Exists(path) ? path : ProjectMarkers.FindRoot(ExistingFile(path), _usersOwnFolders) ?? Path.GetDirectoryName(path)!;

    private static string ExistingFile(string path) =>
        File.Exists(path) ? path : throw new FileNotFoundException(Say($"\"{Path.GetFileName(path)}\" findes ikke længere.", $"\"{Path.GetFileName(path)}\" no longer exists."), path);

    private IEnumerable<string> Arguments(string editorId, string path)
    {
        if (Directory.Exists(path))
        {
            return [path];
        }

        // Both programs take the arguments in order: first the project gets its window, then the file is opened in it.
        // --line makes IntelliJ treat the file as a file. Without it, a pom.xml or build.gradle is opened as a project.
        return ProjectMarkers.FindRoot(ExistingFile(path), _usersOwnFolders) is not { } root ? [path]
            : editorId == IEditors.VsCode ? [root, "--goto", path]
            : [root, "--line", "1", path];
    }

    private EditorInfo? Find(string editorId)
    {
        return Among(Installed) ?? Among(SearchAgain());

        EditorInfo? Among(IReadOnlyList<EditorInfo> editors) =>
            editors.FirstOrDefault(editor => editor.Id.Equals(editorId, StringComparison.OrdinalIgnoreCase));
    }

    private IReadOnlyList<EditorInfo> SearchAgain()
    {
        lock (_gate)
        {
            return Search();
        }
    }

    private IReadOnlyList<EditorInfo> Search()
    {
        _found = EditorLocator.Find(_places);
        _foundUtc = _utcNow();
        return _found;
    }

    private static string MissingMessage(string editorId)
    {
        var name = editorId.ToLowerInvariant() switch
        {
            IEditors.VsCode => "VS Code",
            IEditors.IntelliJ => "IntelliJ",
            IEditors.ClaudeApp => "Claude",
            IEditors.ClaudeTerminal => Say("Claude Code til terminalen", "Claude Code for the terminal"),
            _ => null,
        };
        return name is null
            ? Say($"Stifinder kender ikke programmet \"{editorId}\".", $"Stifinder does not know the program \"{editorId}\".")
            : Say(
                $"{name} er ikke installeret på denne computer, eller også ligger det et sted, Stifinder ikke kender.",
                $"{name} is not installed on this computer, or it is in a place Stifinder does not know.");
    }
}
