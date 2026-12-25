using Stifinder.Core.Settings;

namespace Stifinder.Core.Model;

// What the window needs from the rest. The app is written against these, so it can also run on made-up files (--demo).

public interface IIndexControl : IFileIndex, IAsyncDisposable
{
    /// <summary>Loads the saved index (fast), then scans for changes and watches the folders in the background.</summary>
    Task StartAsync(CancellationToken cancellationToken = default);

    /// <summary>Scans all folders again. Called when the list of folders has changed.</summary>
    Task RescanAsync(CancellationToken cancellationToken = default);

    /// <summary>Forgets everything and reads all files again.</summary>
    Task RebuildAsync(CancellationToken cancellationToken = default);

    /// <summary>Completes when the scan and all text reading are done.</summary>
    Task WaitForIdleAsync(CancellationToken cancellationToken = default);
}

public interface ISmartSearch
{
    /// <summary>Local search, fast enough for every key press. Never calls Claude.</summary>
    SearchResult SearchLocal(string question, int limit = 200, CancellationToken cancellationToken = default);

    /// <summary>
    /// The full search. Uses Claude when it is ready, and falls back to the local result with a
    /// <see cref="SmartAnswer.Notice"/> when Claude cannot answer.
    /// </summary>
    Task<SmartAnswer> AskAsync(string question, CancellationToken cancellationToken = default);
}

public interface ITidyService
{
    Task<TidyPlan> PlanAsync(string folder, bool useAi, CancellationToken cancellationToken = default);

    Task<TidyOutcome> ExecuteAsync(string root, IReadOnlyList<TidyItem> items, IProgress<int>? progress = null, CancellationToken cancellationToken = default);

    /// <summary>Newest first.</summary>
    IReadOnlyList<TidyHistoryItem> History();

    Task<UndoOutcome> UndoAsync(string journalId, CancellationToken cancellationToken = default);
}

public sealed record EditorInfo(string Id, string Name, string ExecutablePath)
{
    /// <summary>True for Claude Code, which works in a folder and cannot be given a file.</summary>
    public bool WantsFolder => Id is IEditors.ClaudeApp or IEditors.ClaudeTerminal;
}

public interface IEditors
{
    const string VsCode = "vscode";
    const string IntelliJ = "intellij";
    const string ClaudeApp = "claude";
    const string ClaudeTerminal = "claude-terminal";

    /// <summary>The ones that are installed: VS Code, IntelliJ, Claude Code as an app and Claude Code in the terminal.</summary>
    IReadOnlyList<EditorInfo> Installed { get; }

    /// <summary>
    /// A folder opens as it is. A file opens inside the project it belongs to, when it belongs to one. Claude Code gets
    /// the project, or the folder the file is in.
    /// Throws <see cref="InvalidOperationException"/> with a Danish message when the editor is missing.
    /// </summary>
    void Open(string editorId, string path);
}

public enum ProjectKind
{
    Other,
    DotNet,
    Java,
    JavaScript,
    Python,
    Mobile,
}

/// <summary>A folder with code: one that has .git or a project file.</summary>
public sealed record ProjectInfo(string Path, string Name, ProjectKind Kind, DateTime LastChangedUtc);

public interface IProjects
{
    /// <summary>Projects in the index, the most recently changed first.</summary>
    IReadOnlyList<ProjectInfo> Recent(int limit = 12);
}

/// <summary>File work the user does by hand in the window. Windows shows its own dialogs for progress and name clashes.</summary>
public interface IDesktopFiles : IFileOperations
{
    void CopyInto(IReadOnlyList<string> paths, string targetFolder, IntPtr owner);

    void MoveInto(IReadOnlyList<string> paths, string targetFolder, IntPtr owner);

    void RecycleAll(IReadOnlyList<string> paths, IntPtr owner);

    /// <summary>Returns the new full path. Throws <see cref="IOException"/> with a Danish message when the name is taken or not allowed.</summary>
    string Rename(string path, string newName);

    /// <summary>Returns the full path. Picks "Ny mappe (2)" and so on when the name is taken.</summary>
    /// <param name="name">Left out, it is what Windows calls a new folder.</param>
    string CreateFolder(string parent, string? name = null);
}

public interface IShellActions
{
    void Open(string path);

    void OpenWith(string path);

    /// <summary>Opens Windows' own Explorer with the item selected.</summary>
    void ShowInExplorer(string path);

    void OpenTerminal(string folder);

    void ShowProperties(string path, IntPtr owner);
}

/// <summary>The entries in Windows' own right-click menu. Writes only to the current user's part of the registry.</summary>
public interface IShellMenu
{
    bool IsInstalled { get; }

    void Install(string applicationPath);

    void Remove();

    /// <summary>
    /// Windows 11 hides classic entries under "Vis flere indstillinger". This switches the whole classic menu on
    /// or off for the user, and takes effect when Explorer has been restarted.
    /// </summary>
    bool ClassicMenuEnabled { get; set; }
}

public interface IAutostart
{
    bool IsEnabled { get; }

    void SetEnabled(bool enabled, string applicationPath);
}

/// <summary>Claude API key, encrypted for the Windows user. The key itself is never shown again or logged.</summary>
public interface IKeyStore
{
    bool HasKey { get; }

    /// <summary>The last four characters, to recognize the key by.</summary>
    string? Hint { get; }

    void Save(string key);

    void Remove();

    string? Read();
}

public enum StartMode
{
    Window,
    Background,
    Editor,
    ShowItem,
    Tidy,
}

/// <summary>What the program was started to do. See docs/design.md for the arguments.</summary>
public sealed record StartArguments(StartMode Mode, string? Path = null, string? EditorId = null, bool Demo = false);

/// <summary>Everything the window uses.</summary>
public sealed record AppServices(
    AppPaths Paths,
    SettingsStore Settings,
    IIndexControl Index,
    ISmartSearch Search,
    ITidyService Tidy,
    IAssistant Assistant,
    IKeyStore Keys,
    IEditors Editors,
    IProjects Projects,
    IDesktopFiles Files,
    IShellActions Shell,
    IShellMenu ShellMenu,
    IAutostart Autostart);
