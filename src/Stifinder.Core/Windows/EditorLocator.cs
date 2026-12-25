using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using Stifinder.Core.Model;

namespace Stifinder.Core.Windows;

/// <summary>Where to look for editors. Tests point it at folders and keys of their own.</summary>
/// <param name="LocalAppData">Programs installed for the user alone.</param>
/// <param name="ProgramFiles">Programs installed for everybody.</param>
/// <param name="RegistryRoots">HKEY_CURRENT_USER and HKEY_LOCAL_MACHINE.</param>
/// <param name="SearchPath">The folders in PATH.</param>
internal sealed record EditorPlaces(
    string LocalAppData,
    IReadOnlyList<string> ProgramFiles,
    IReadOnlyList<RegistryKey> RegistryRoots,
    IReadOnlyList<string> SearchPath)
{
    /// <summary>The user's own folder, where Claude Code installs itself.</summary>
    public string Home { get; init; } = "";

    /// <summary>The folder with the Claude app. Asked each time, because an update moves it.</summary>
    public Func<string?> ClaudePackage { get; init; } = () => null;

    /// <summary>Windows Terminal, or null when it is not installed.</summary>
    public string? Terminal { get; init; }

    public static EditorPlaces OnThisComputer() => new(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        [
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
        ],
        [Registry.CurrentUser, Registry.LocalMachine],
        (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
    {
        Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        ClaudePackage = ClaudeLocator.PackageFolder,
        Terminal = WindowsTerminal.Find(),
    };
}

/// <summary>Finds VS Code and IntelliJ IDEA where they are normally installed. Claude Code has <see cref="ClaudeLocator"/>.</summary>
internal static partial class EditorLocator
{
    private const string CodeExe = "Code.exe";
    private const string IdeaExe = "idea64.exe";
    private const string CurrentVersion = @"Software\Microsoft\Windows\CurrentVersion\";
    private const string CurrentVersion32 = @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\";

    public static IReadOnlyList<EditorInfo> Find(EditorPlaces places)
    {
        var found = new List<EditorInfo>();
        if (FindCode(places) is { } code)
        {
            found.Add(new(IEditors.VsCode, "VS Code", code));
        }

        if (FindIdea(places) is { } idea)
        {
            found.Add(new(IEditors.IntelliJ, "IntelliJ", idea));
        }

        if (ClaudeLocator.App(places) is { } app)
        {
            found.Add(new(IEditors.ClaudeApp, "Claude Code", app));
        }

        if (ClaudeLocator.Terminal(places) is { } terminal)
        {
            found.Add(new(IEditors.ClaudeTerminal, "Claude Code (terminal)", terminal));
        }

        return found;
    }

    private static string? FindCode(EditorPlaces places)
    {
        IEnumerable<string> candidates =
        [
            Path.Combine(places.LocalAppData, "Programs", "Microsoft VS Code", CodeExe),
            .. places.ProgramFiles.Where(folder => folder.Length > 0).Select(folder => Path.Combine(folder, "Microsoft VS Code", CodeExe)),
        ];
        return candidates.FirstOrDefault(File.Exists)
            ?? FromAppPaths(places, CodeExe).FirstOrDefault(File.Exists)
            ?? FromInstalledPrograms(places, "Microsoft Visual Studio Code").Select(folder => Path.Combine(folder, CodeExe)).FirstOrDefault(File.Exists)
            ?? FromSearchPath(places, CodeExe, "code.cmd").FirstOrDefault(File.Exists);
    }

    private static string? FindIdea(EditorPlaces places)
    {
        var folders = new List<string>();
        folders.AddRange(places.ProgramFiles.Where(folder => folder.Length > 0).SelectMany(folder => Subfolders(Path.Combine(folder, "JetBrains"), "IntelliJ IDEA*")));
        folders.AddRange(Subfolders(Path.Combine(places.LocalAppData, "Programs"), "IntelliJ IDEA*"));

        // Toolbox before version 2: apps\IDEA-U\ch-0\262.10315.125
        var toolbox = Path.Combine(places.LocalAppData, "JetBrains", "Toolbox", "apps");
        folders.AddRange(Subfolders(toolbox, "IDEA*").Concat(Subfolders(toolbox, "intellij*"))
            .SelectMany(app => Subfolders(app, "ch-*"))
            .SelectMany(channel => Subfolders(channel, "*")));
        folders.AddRange(FromInstalledPrograms(places, "IntelliJ IDEA"));

        return Newest(folders.Select(folder => Path.Combine(folder, "bin", IdeaExe)))
            ?? Newest(FromAppPaths(places, IdeaExe).Concat(FromSearchPath(places, IdeaExe, "idea.bat")));
    }

    /// <summary>The highest version of the ones that exist. 2026.10 is newer than 2026.9.</summary>
    private static string? Newest(IEnumerable<string> executables) =>
        executables.Where(File.Exists).Distinct(StringComparer.OrdinalIgnoreCase).MaxBy(IdeaVersion);

    private static Version IdeaVersion(string executable)
    {
        var folder = Path.GetDirectoryName(Path.GetDirectoryName(executable))!;
        return ParseVersion(ProductVersion(folder)) ?? ParseVersion(Path.GetFileName(folder)) ?? new Version(0, 0);
    }

    private static string? ProductVersion(string folder)
    {
        try
        {
            using var stream = File.OpenRead(Path.Combine(folder, "product-info.json"));
            using var document = JsonDocument.Parse(stream);
            return document.RootElement.TryGetProperty("version", out var version) ? version.GetString() : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    private static Version? ParseVersion(string? text)
    {
        if (text is null || !Version.TryParse(VersionNumber().Match(text).Value, out var version))
        {
            return null;
        }

        // Build 262.10315 belongs to 2026.2, and has to be comparable with it.
        return version.Major is > 100 and < 1000
            ? new Version(2000 + (version.Major / 10), version.Major % 10, version.Minor, Math.Max(version.Build, 0))
            : version;
    }

    private static IEnumerable<string> FromAppPaths(EditorPlaces places, string executable)
    {
        foreach (var root in places.RegistryRoots)
        {
            using var key = root.OpenSubKey($@"{CurrentVersion}App Paths\{executable}");
            if (key?.GetValue(null) is string { Length: > 0 } path)
            {
                yield return path.Trim('"');
            }
        }
    }

    /// <summary>The folders of programs in Windows' list of installed programs whose name begins with this.</summary>
    private static IEnumerable<string> FromInstalledPrograms(EditorPlaces places, string name)
    {
        foreach (var root in places.RegistryRoots)
        {
            foreach (var version in new[] { CurrentVersion, CurrentVersion32 })
            {
                using var list = root.OpenSubKey(version + "Uninstall");
                foreach (var program in list?.GetSubKeyNames() ?? [])
                {
                    using var key = list!.OpenSubKey(program);
                    if (key?.GetValue("DisplayName") is string title &&
                        title.StartsWith(name, StringComparison.OrdinalIgnoreCase) &&
                        key.GetValue("InstallLocation") is string { Length: > 0 } folder)
                    {
                        yield return folder.Trim('"');
                    }
                }
            }
        }
    }

    /// <summary>PATH holds either the program itself, or a bin folder with a script and the program one folder up.</summary>
    private static IEnumerable<string> FromSearchPath(EditorPlaces places, string executable, string script)
    {
        foreach (var folder in places.SearchPath.Select(folder => folder.Trim().Trim('"')).Where(Path.IsPathFullyQualified))
        {
            yield return Path.Combine(folder, executable);
            if (File.Exists(Path.Combine(folder, script)) && Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(folder)) is { } parent)
            {
                yield return Path.Combine(parent, executable);
            }
        }
    }

    private static string[] Subfolders(string folder, string pattern)
    {
        try
        {
            return Directory.Exists(folder) ? Directory.GetDirectories(folder, pattern) : [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    [GeneratedRegex(@"\d+(\.\d+){1,3}")]
    private static partial Regex VersionNumber();
}
