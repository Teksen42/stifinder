using System.Collections.Frozen;

namespace Stifinder.Core.Indexing;

/// <summary>What the index leaves out: things programs make for themselves, and the folders the user has excluded.</summary>
internal sealed class ScanRules
{
    /// <summary>Marks a Python environment, whatever the folder is called.</summary>
    public const string PythonEnvironmentFile = "pyvenv.cfg";

    private static readonly FrozenSet<string> ToolFolders = Set(
        "node_modules bower_components jspm_packages .git .svn .hg .gradle .idea .vs .vscode-test .fleet venv .venv __pycache__ " +
        ".pytest_cache .mypy_cache .ruff_cache .tox .nox .ipynb_checkpoints .dart_tool .next .nuxt .expo .svelte-kit .angular " +
        ".turbo .parcel-cache .cache .npm .yarn .pnpm-store .nuget .m2 .terraform .serverless .vercel .netlify .kotlin .cxx " +
        ".externalNativeBuild .metals .bloop .stack-work .eggs DerivedData xcuserdata $RECYCLE.BIN AppData .tmp.drivedownload " +
        ".tmp.driveupload");

    private static readonly FrozenSet<string> CompilerFolders = Set("bin obj");

    private static readonly FrozenSet<string> OutputFolders = Set("bin obj target build dist out coverage Pods vendor");

    private static readonly FrozenSet<string> ProjectFiles = Set(
        "package.json pom.xml build.gradle build.gradle.kts settings.gradle settings.gradle.kts Cargo.toml go.mod pyproject.toml " +
        "setup.py pubspec.yaml CMakeLists.txt composer.json Gemfile Podfile build.sbt build.xml .classpath platformio.ini angular.json");

    private static readonly string[] ProjectExtensions =
        [".csproj", ".fsproj", ".vbproj", ".vcxproj", ".sln", ".slnx", ".iml", ".xcodeproj", ".xcworkspace", ".uproject"];

    private static readonly FrozenSet<string> SystemFiles = Set("desktop.ini Thumbs.db ehthumbs.db .DS_Store ntuser.dat");

    private readonly string[] _excluded;

    public ScanRules(IEnumerable<string> excludedFolders) =>
        _excluded = [.. excludedFolders.Select(PathText.Clean).OfType<string>()];

    public static bool IsToolFolder(ReadOnlySpan<char> name) => ToolFolders.GetAlternateLookup<ReadOnlySpan<char>>().Contains(name);

    /// <summary>
    /// "bin" and "build" are also names people use, so they only count as output right next to a project file. bin and obj
    /// also count further down inside a project; the others can be source folders there.
    /// </summary>
    public static bool IsBuildOutput(string name, bool nextToProjectFile, bool insideProject) =>
        (nextToProjectFile && OutputFolders.Contains(name)) || (insideProject && CompilerFolders.Contains(name));

    public static bool IsProjectFile(string name) =>
        ProjectFiles.Contains(name) || ProjectExtensions.Any(extension => name.EndsWith(extension, StringComparison.OrdinalIgnoreCase));

    public static bool SkipsFile(string name, FileAttributes attributes) =>
        IsHiddenSystem(attributes) || name.StartsWith("~$", StringComparison.Ordinal) || SystemFiles.Contains(name);

    public static bool IsHiddenSystem(FileAttributes attributes) =>
        (attributes & (FileAttributes.Hidden | FileAttributes.System)) == (FileAttributes.Hidden | FileAttributes.System);

    public bool IsExcluded(string path) => _excluded.Any(folder => PathText.IsAtOrUnder(path, folder));

    private static FrozenSet<string> Set(string names) => names.Split(' ').ToFrozenSet(StringComparer.OrdinalIgnoreCase);
}

internal static class PathText
{
    /// <summary>The full path without a separator at the end, or null when it is not a path.</summary>
    public static string? Clean(string path)
    {
        try
        {
            return string.IsNullOrWhiteSpace(path) ? null : Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    public static bool IsAtOrUnder(string path, string folder) =>
        path.StartsWith(folder, StringComparison.OrdinalIgnoreCase) &&
        (path.Length == folder.Length || Path.EndsInDirectorySeparator(folder) || path[folder.Length] == Path.DirectorySeparatorChar);

    public static bool IsUnder(string path, string folder) => path.Length > folder.Length && IsAtOrUnder(path, folder);

    /// <summary>Walks up from the path, so it is quick however many folders there are.</summary>
    public static bool IsBelowAny(string path, HashSet<string> folders)
    {
        if (folders.Count == 0)
        {
            return false;
        }

        var lookup = folders.GetAlternateLookup<ReadOnlySpan<char>>();
        for (var parent = Path.GetDirectoryName(path.AsSpan()); parent.Length > 0; parent = Path.GetDirectoryName(parent))
        {
            if (lookup.Contains(parent))
            {
                return true;
            }
        }

        return false;
    }

    public static bool IsAtOrBelowAny(string path, HashSet<string> folders) => folders.Contains(path) || IsBelowAny(path, folders);

    /// <summary>Clean paths, without the folders that lie inside another one.</summary>
    public static IReadOnlyList<string> Roots(IEnumerable<string> folders)
    {
        var clean = folders.Select(Clean).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return [.. clean.Where(folder => !clean.Any(other => IsUnder(folder, other)))];
    }
}
