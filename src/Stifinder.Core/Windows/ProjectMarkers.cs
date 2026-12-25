using Stifinder.Core.Model;
using Stifinder.Core.Settings;

namespace Stifinder.Core.Windows;

/// <summary>What makes a folder a project, and the folders that never are one.</summary>
internal static class ProjectMarkers
{
    /// <summary>
    /// The user profile, the desktop, Documents, OneDrive and so on. A stray .git or package.json there must not turn
    /// everything the user owns into one project.
    /// </summary>
    public static IReadOnlySet<string> UsersOwnFolders() => AsSet(
    [
        KnownFolders.UserProfile,
        .. KnownFolders.All().Select(folder => folder.Path),

        // A student or employee can have a private OneDrive beside the one from school or work.
        Environment.GetEnvironmentVariable("OneDriveConsumer") ?? "",
        Environment.GetEnvironmentVariable("OneDriveCommercial") ?? "",
    ]);

    public static IReadOnlySet<string> AsSet(IEnumerable<string> folders) =>
        folders.Where(folder => folder.Length > 0).Select(Path.TrimEndingDirectorySeparator).ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>True for the user's own folders and for the root of a drive or a network share.</summary>
    public static bool IsTooBroad(string folder, IReadOnlySet<string> usersOwnFolders) =>
        usersOwnFolders.Contains(folder) || Path.GetDirectoryName(folder) is null;

    /// <summary>The nearest folder above the file that is a project, or null.</summary>
    public static string? FindRoot(string file, IReadOnlySet<string> usersOwnFolders)
    {
        for (var folder = Path.GetDirectoryName(file); folder is not null; folder = Path.GetDirectoryName(folder))
        {
            if (IsTooBroad(folder, usersOwnFolders))
            {
                return null;
            }

            if (HasMarker(folder))
            {
                return folder;
            }
        }

        return null;
    }

    /// <summary>True when a folder with an item of this name in it is a project.</summary>
    public static bool IsMarker(string name) => KindOf(name) is not null;

    /// <summary>The kind of project the name points at, or null when it says nothing about that.</summary>
    public static ProjectKind? KindOf(string name) => name.ToLowerInvariant() switch
    {
        ".git" or ".idea" => ProjectKind.Other,
        "pom.xml" or "build.gradle" or "build.gradle.kts" or "settings.gradle" or "settings.gradle.kts" => ProjectKind.Java,
        "package.json" => ProjectKind.JavaScript,
        "pyproject.toml" => ProjectKind.Python,
        var other when other.EndsWith(".sln", StringComparison.Ordinal) || other.EndsWith(".slnx", StringComparison.Ordinal) => ProjectKind.DotNet,
        _ => null,
    };

    private static bool HasMarker(string folder)
    {
        try
        {
            return Directory.EnumerateFileSystemEntries(folder).Any(path => IsMarker(Path.GetFileName(path)));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
