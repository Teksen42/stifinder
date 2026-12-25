using Stifinder.App.Files;
using Stifinder.App.ViewModels;
using Stifinder.Core.Model;
using Stifinder.Core.Settings;
using Stifinder.Core.Text;
using Stifinder.Core.Windows;

namespace Stifinder.App.Demo;

internal sealed class DemoKeys : IKeyStore
{
    private string? _key = "demo-8K2q";

    public bool HasKey => _key is not null;

    public string? Hint => _key?[^Math.Min(4, _key.Length)..];

    public void Save(string key) => _key = key;

    public void Remove() => _key = null;

    public string? Read() => _key;
}

internal sealed class DemoAssistant(IKeyStore keys, SettingsStore settings) : IAssistant
{
    public bool IsReady => keys.HasKey && settings.Load().AiEnabled;

    public Task<Interpretation> InterpretAsync(string question, DateOnly today, CancellationToken cancellationToken = default) => throw new AssistantException(Speech.Say("Demoen spørger ikke Claude.", "The demo does not ask Claude."));

    public Task<RankedAnswer> RankAsync(string question, IReadOnlyList<RankCandidate> candidates, CancellationToken cancellationToken = default) => throw new AssistantException(Speech.Say("Demoen spørger ikke Claude.", "The demo does not ask Claude."));

    public Task<TidySuggestion> SuggestTidyAsync(string folderName, IReadOnlyList<TidyFile> files, IReadOnlyList<string> existingFolders, CancellationToken cancellationToken = default) => throw new AssistantException(Speech.Say("Demoen spørger ikke Claude.", "The demo does not ask Claude."));

    public async Task TestAsync(CancellationToken cancellationToken = default)
    {
        await Task.Delay(900, cancellationToken);
        if (!keys.HasKey)
        {
            throw new AssistantException(AssistantError.NoKey, Speech.Say("Der er ikke gemt en nøgle.", "No key has been saved."));
        }
    }
}

/// <summary>Says what would have been opened, instead of opening it.</summary>
internal sealed class DemoShell(Action<string> tell) : IShellActions, IEditors
{
    public IReadOnlyList<EditorInfo> Installed { get; } =
    [
        new(IEditors.VsCode, "Visual Studio Code", FirstExisting(
            Environment.ExpandEnvironmentVariables(@"%LOCALAPPDATA%\Programs\Microsoft VS Code\Code.exe"),
            @"C:\Program Files\Microsoft VS Code\Code.exe")),
        new(IEditors.IntelliJ, "IntelliJ IDEA", FindIntelliJ()),
        new(IEditors.ClaudeApp, "Claude Code", RealPath(IEditors.ClaudeApp)),
        new(IEditors.ClaudeTerminal, "Claude Code (terminal)", RealPath(IEditors.ClaudeTerminal)),
    ];

    public void Open(string path) => Tell($"“{Path.GetFileName(path)}” åbner i sit eget program", $"“{Path.GetFileName(path)}” opens in its own program");

    public void Open(string editorId, string path) => Tell($"“{Path.GetFileName(path)}” åbner i {ItemMenu.ShortName(Installed.First(editor => editor.Id == editorId))}", $"“{Path.GetFileName(path)}” opens in {ItemMenu.ShortName(Installed.First(editor => editor.Id == editorId))}");

    public void OpenWith(string path) => Tell("Windows spørger, hvilket program der skal bruges", "Windows asks which program to use");

    public void ShowInExplorer(string path) => Tell($"“{Path.GetFileName(path)}” vises i Windows' egen Stifinder", $"“{Path.GetFileName(path)}” is shown in File Explorer");

    public void OpenTerminal(string folder) => Tell($"Terminalen åbner i “{Path.GetFileName(folder)}”", $"The terminal opens in “{Path.GetFileName(folder)}”");

    public void ShowProperties(string path, IntPtr owner) => Tell($"Windows viser egenskaber for “{Path.GetFileName(path)}”", $"Windows shows the properties of “{Path.GetFileName(path)}”");

    public void Browse(Uri address) => Tell($"Browseren åbner {address.IdnHost}", $"The browser opens {address.IdnHost}");

    private void Tell(string danish, string english) => tell(Speech.Say(danish, english) + " (demo)");

    private static string FirstExisting(params string[] paths) => Array.Find(paths, File.Exists) ?? paths[0];

    /// <summary>Only for the icon. Nothing is started in the demo.</summary>
    private static string RealPath(string id) => new Editors().Installed.FirstOrDefault(editor => editor.Id == id)?.ExecutablePath ?? @"C:\Program Files\Claude\claude.exe";

    private static string FindIntelliJ()
    {
        const string root = @"C:\Program Files\JetBrains";
        var newest = Directory.Exists(root) ? Directory.EnumerateDirectories(root, "IntelliJ*").Order(StringComparer.Ordinal).LastOrDefault() : null;
        return Path.Combine(newest ?? root, @"bin\idea64.exe");
    }
}

internal sealed class DemoClipboard : IFileClipboard
{
    private ClipboardFiles? _files;

    public void Set(IReadOnlyList<string> paths, bool cut) => _files = new(paths, cut);

    public ClipboardFiles? Get() => _files;

    public void SetText(string text) => _files = null;

    public void Clear() => _files = null;
}

internal sealed class DemoShellMenu : IShellMenu
{
    public bool IsInstalled { get; private set; }

    public bool ClassicMenuEnabled { get; set; }

    public void Install(string applicationPath) => IsInstalled = true;

    public void Remove() => IsInstalled = false;
}

internal sealed class DemoAutostart : IAutostart
{
    public bool IsEnabled { get; private set; }

    public void SetEnabled(bool enabled, string applicationPath) => IsEnabled = enabled;
}

internal sealed class DemoProjects(DemoIndex index) : IProjects
{
    public IReadOnlyList<ProjectInfo> Recent(int limit = 12) =>
    [
        .. index.Snapshot()
            .Where(entry => entry.IsFolder && entry.Directory.EndsWith(@"\GitHub", StringComparison.Ordinal))
            .OrderByDescending(entry => entry.ModifiedUtc)
            .Take(limit)
            .Select(entry => new ProjectInfo(entry.Path, entry.Name, KindOf(entry.Path), entry.ModifiedUtc)),
    ];

    private ProjectKind KindOf(string path) => index.Snapshot().Where(entry => entry.Directory == path).Select(entry => entry.Extension).ToHashSet() switch
    {
        var found when found.Contains("slnx") => ProjectKind.DotNet,
        var found when found.Contains("json") => ProjectKind.JavaScript,
        var found when found.Contains("xml") => ProjectKind.Java,
        var found when found.Contains("txt") => ProjectKind.Python,
        var found when found.Contains("yaml") => ProjectKind.Mobile,
        _ => ProjectKind.Other,
    };
}
