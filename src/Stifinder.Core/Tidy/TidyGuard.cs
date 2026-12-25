using Stifinder.Core.Settings;
using Stifinder.Core.Windows;
using static Stifinder.Core.Text.Speech;

namespace Stifinder.Core.Tidy;

internal sealed record ProtectedPlace(string Path, string Reason);

/// <summary>
/// Places the tidy-up stays out of. <paramref name="Inside"/> covers everything below a place, <paramref name="Exactly"/>
/// only the place itself. <paramref name="Personal"/> are folders where all sorts of files land, so a stray package.json
/// there does not make the folder a project.
/// </summary>
internal sealed record ProtectedPlaces(IReadOnlyList<ProtectedPlace> Inside, IReadOnlyList<ProtectedPlace> Exactly, IReadOnlyList<string> Personal)
{
    private static string Programs => Say(
        "Her ligger programmerne på computeren. Flyttes deres filer, holder de op med at virke.",
        "The programs on the computer are here. If their files are moved, they stop working.");
    private static string ProgramData => Say(
        "Her gemmer programmerne deres egne filer. Flyttes de, kan programmerne gå i stykker.",
        "Programs keep their own files here. If they are moved, the programs may break.");

    public static ProtectedPlaces OnThisComputer(AppPaths paths)
    {
        var user = ForUser(
            KnownFolders.UserProfile,
            [.. OneDriveRoots()],
            [KnownFolders.Desktop, KnownFolders.Downloads, KnownFolders.Documents, KnownFolders.Pictures]);
        return user with
        {
            Inside =
            [
                new(paths.Root, Say("Her gemmer Stifinder sine egne filer.", "Stifinder keeps its own files here.")),
                .. user.Inside,
                .. Special(Environment.SpecialFolder.Windows, Say(
                    "Det er Windows' egne filer. De skal blive, hvor de er.",
                    "These are Windows' own files. They have to stay where they are.")),
                .. Special(Environment.SpecialFolder.ProgramFiles, Programs),
                .. Special(Environment.SpecialFolder.ProgramFilesX86, Programs),
                .. Special(Environment.SpecialFolder.CommonApplicationData, ProgramData),
                .. Special(Environment.SpecialFolder.ApplicationData, ProgramData),
                .. Special(Environment.SpecialFolder.LocalApplicationData, ProgramData),
            ],
        };
    }

    public static ProtectedPlaces ForUser(string profile, IReadOnlyList<string> oneDriveRoots, IReadOnlyList<string> personal) => new(
        [new(Path.Combine(profile, "AppData"), ProgramData)],
        [
            new(profile, Say(
                "Det er din brugermappe. Vælg en af mapperne i den, for eksempel Overførsler.",
                "This is your user folder. Choose one of the folders in it, such as Downloads.")),
            new(Path.GetDirectoryName(profile) ?? profile, Say("Her ligger alle brugernes mapper. Vælg en af dine egne.", "Everybody's folders are here. Choose one of your own.")),
            .. oneDriveRoots.Select(root => new ProtectedPlace(root, Say(
                "Det er hele dit OneDrive. Vælg en af mapperne i det.",
                "This is your whole OneDrive. Choose one of the folders in it."))),
        ],
        personal);

    private static IEnumerable<string> OneDriveRoots()
    {
        foreach (var name in (string[])["OneDrive", "OneDriveCommercial", "OneDriveConsumer"])
        {
            if (Environment.GetEnvironmentVariable(name) is { Length: > 0 } root)
            {
                yield return root;
            }
        }

        // The variables only name one account of each sort. The folders follow a pattern.
        string[] found = [];
        try
        {
            found = Directory.GetDirectories(KnownFolders.UserProfile, "OneDrive*");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Then the variables have to do.
        }

        foreach (var root in found)
        {
            yield return root;
        }
    }

    private static IEnumerable<ProtectedPlace> Special(Environment.SpecialFolder folder, string reason) =>
        Environment.GetFolderPath(folder) is { Length: > 0 } path ? [new(path, reason)] : [];
}

/// <summary>Says no to folders where moving files would break something.</summary>
internal sealed class TidyGuard(ProtectedPlaces protectedPlaces)
{
    // A place can itself be a link, for example a Downloads folder that was moved to another drive.
    private readonly ProtectedPlaces _places = new(
        [.. protectedPlaces.Inside, .. protectedPlaces.Inside.Select(place => place with { Path = NativeFiles.RealPath(place.Path) })],
        [.. protectedPlaces.Exactly, .. protectedPlaces.Exactly.Select(place => place with { Path = NativeFiles.RealPath(place.Path) })],
        [.. protectedPlaces.Personal, .. protectedPlaces.Personal.Select(NativeFiles.RealPath)]);

    private static readonly HashSet<string> Repository = new(StringComparer.OrdinalIgnoreCase) { ".git", ".hg", ".svn" };

    private static readonly HashSet<string> ProjectFiles = new(StringComparer.OrdinalIgnoreCase)
    {
        ".idea", "pom.xml", "build.gradle", "build.gradle.kts", "settings.gradle", "settings.gradle.kts", "package.json", "tsconfig.json",
        "pyproject.toml", "setup.py", "requirements.txt", "Cargo.toml", "go.mod", "composer.json", "Gemfile", "CMakeLists.txt", "Makefile",
        "pubspec.yaml", "Package.swift",
    };

    private static readonly HashSet<string> ProjectExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".sln", ".slnx", ".csproj", ".fsproj", ".vbproj", ".vcxproj", ".xcodeproj", ".iml",
    };

    private static readonly EnumerationOptions Everything = new() { AttributesToSkip = 0, IgnoreInaccessible = true };

    /// <summary>The reason why this folder must be left alone, or null when it is fine. The folder does not have to exist.</summary>
    public string? Refuse(string folder)
    {
        var given = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        var real = Path.TrimEndingDirectorySeparator(NativeFiles.RealPath(given));
        foreach (var path in (string[])[given, real])
        {
            if (IsDriveRoot(path))
            {
                return Say("Et helt drev kan ikke ryddes op. Vælg en mappe på det.", "A whole drive cannot be tidied. Choose a folder on it.");
            }

            if (_places.Inside.FirstOrDefault(place => IsSameOrInside(path, place.Path)) is { } inside)
            {
                return inside.Reason;
            }

            if (_places.Exactly.FirstOrDefault(place => IsSame(path, place.Path)) is { } exactly)
            {
                return exactly.Reason;
            }

            if (path.Split(Path.DirectorySeparatorChar).Any(part => part.Equals("$Recycle.Bin", StringComparison.OrdinalIgnoreCase) || part.Equals("System Volume Information", StringComparison.OrdinalIgnoreCase)))
            {
                return Say("Det er Windows' egne filer. De skal blive, hvor de er.", "These are Windows' own files. They have to stay where they are.");
            }
        }

        if (Around(real, (path, isPersonal) => HasMarker(path, repositoryOnly: isPersonal) ? Path.GetFileName(path) : null) is { } project)
        {
            return Say(
                $"Mappen hører til kodeprojektet \"{project.Name}\". Filerne i et projekt skal blive, hvor de er.",
                $"The folder belongs to the code project \"{project.Name}\". The files in a project have to stay where they are.");
        }

        // A program in the downloads folder says nothing about the folders beside it.
        return Around(real, (path, isPersonal) => isPersonal && !IsSame(path, real) ? null : ProgramIn(path, ignoreInstallers: isPersonal)) is { } program
            ? IsSame(program.Folder, real)
                ? Say(
                    $"Her ligger programmet \"{program.Name}\" sammen med de filer, det skal bruge. Flyttes de, holder det op med at virke. Læg programmet i en mappe for sig selv, hvis resten skal ryddes op.",
                    $"The program \"{program.Name}\" is here with the files it needs. If they are moved, it stops working. Put the program in a folder of its own if you want the rest tidied.")
                : Say(
                    $"Mappen hører til programmet \"{program.Name}\". Flyttes filerne, kan det holde op med at virke.",
                    $"The folder belongs to the program \"{program.Name}\". If its files are moved, it may stop working.")
            : null;
    }

    /// <summary>True for a folder with a repository or a project file directly in it.</summary>
    public static bool IsProject(string folder) => HasMarker(folder, repositoryOnly: false);

    /// <summary>True for a project or a program. Its files belong together, and other files do not belong there.</summary>
    public static bool IsWhole(string folder) => IsProject(folder) || ProgramIn(folder, ignoreInstallers: false) is not null;

    public static bool IsSame(string one, string other) =>
        string.Equals(Path.TrimEndingDirectorySeparator(one), Path.TrimEndingDirectorySeparator(other), StringComparison.OrdinalIgnoreCase);

    private static bool IsSameOrInside(string path, string place) =>
        IsSame(path, place) || path.StartsWith(Path.TrimEndingDirectorySeparator(place) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    private static bool IsDriveRoot(string path) => IsSame(path, Path.GetPathRoot(path) ?? "");

    /// <summary>The folder or the nearest one around it that <paramref name="nameOf"/> has a name for. The second argument is true for personal folders.</summary>
    private (string Folder, string Name)? Around(string folder, Func<string, bool, string?> nameOf)
    {
        for (var current = folder; current is not null && !IsDriveRoot(current); current = Path.GetDirectoryName(current))
        {
            // Settings kept in git in the user's own folder do not make everything the user has a project.
            if (_places.Exactly.Any(place => IsSame(current, place.Path)))
            {
                return null;
            }

            if (nameOf(current, _places.Personal.Any(personal => IsSame(current, personal))) is { } name)
            {
                return (current, name);
            }
        }

        return null;
    }

    /// <summary>
    /// The .exe that lies next to .dll files. Such a program runs from its folder without having been installed, and
    /// nobody can tell which of the other files it needs. Installers are ignored where one expects to find them.
    /// </summary>
    private static string? ProgramIn(string folder, bool ignoreInstallers)
    {
        string? program = null;
        var hasLibrary = false;
        try
        {
            foreach (var name in Directory.EnumerateFiles(folder, "*", Everything).Select(path => Path.GetFileName(path)))
            {
                hasLibrary |= name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase);
                if (program is null && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && !(ignoreInstallers && TidyRules.IsInstallerName(name)))
                {
                    program = name;
                }

                if (hasLibrary && program is not null)
                {
                    return program;
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // What cannot be read cannot be tidied either.
        }

        return null;
    }

    private static bool HasMarker(string folder, bool repositoryOnly)
    {
        try
        {
            return Directory.EnumerateFileSystemEntries(folder, "*", Everything).Any(entry =>
            {
                var name = Path.GetFileName(entry);
                return Repository.Contains(name) || (!repositoryOnly && (ProjectFiles.Contains(name) || ProjectExtensions.Contains(Path.GetExtension(name))));
            });
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
