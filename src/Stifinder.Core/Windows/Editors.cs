using System.ComponentModel;
using System.Diagnostics;
using Stifinder.Core.Model;

namespace Stifinder.Core.Windows;

/// <summary>Opens folders and files in VS Code and IntelliJ IDEA.</summary>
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
        var info = new ProcessStartInfo(editor.ExecutablePath) { UseShellExecute = false };

        // Set when we are started from inside VS Code or another Electron app, and makes Code.exe run without a window.
        info.Environment.Remove("ELECTRON_RUN_AS_NODE");
        foreach (var argument in Arguments(editor.Id, full))
        {
            info.ArgumentList.Add(argument);
        }

        try
        {
            _starter.Start(info);
        }
        catch (Win32Exception e)
        {
            throw new InvalidOperationException($"{editor.Name} kunne ikke startes. Prøv at åbne det fra Start.", e);
        }
    }

    private IEnumerable<string> Arguments(string editorId, string path)
    {
        if (Directory.Exists(path))
        {
            return [path];
        }

        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"\"{Path.GetFileName(path)}\" findes ikke længere.", path);
        }

        // Both programs take the arguments in order: first the project gets its window, then the file is opened in it.
        // --line makes IntelliJ treat the file as a file. Without it, a pom.xml or build.gradle is opened as a project.
        return ProjectMarkers.FindRoot(path, _usersOwnFolders) is not { } root ? [path]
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
            _ => null,
        };
        return name is null
            ? $"Stifinder kender ikke programmet \"{editorId}\"."
            : $"{name} er ikke installeret på denne computer, eller også ligger det et sted, Stifinder ikke kender.";
    }
}
