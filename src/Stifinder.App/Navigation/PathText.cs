using Stifinder.Core.Settings;
using static Stifinder.Core.Text.Speech;

namespace Stifinder.App.Navigation;

internal enum PathKind
{
    Missing,
    File,
    Folder,
}

/// <summary>What the text in the path field means. Either a folder, or a message that says why not.</summary>
internal sealed record PathTarget(string? Folder, string? Select, string? Error)
{
    /// <summary>The whole path, when there is nothing there.</summary>
    public string? Missing { get; init; }
}

/// <summary>One step of a path. Steps above the nearest known folder are kept in a menu to save room.</summary>
internal sealed record Crumb(string Name, string Path, bool IsAbove, bool IsLast)
{
    /// <summary>What a screen reader says about the row.</summary>
    public override string ToString() => Name;
}

internal static class PathText
{
    public static PathTarget Resolve(string text, string? currentFolder, Func<string, PathKind> look)
    {
        var typed = text.Trim().Trim('"').Trim();
        if (typed.Length == 0)
        {
            return new(null, null, Say("Skriv stien til en mappe.", "Type the path to a folder."));
        }

        string full;
        try
        {
            if (typed.StartsWith("file:", StringComparison.OrdinalIgnoreCase) && Uri.TryCreate(typed, UriKind.Absolute, out var uri))
            {
                typed = uri.LocalPath;
            }

            typed = Environment.ExpandEnvironmentVariables(typed);
            if (typed is [_, ':'])
            {
                typed += Path.DirectorySeparatorChar; // "C:" alone means the folder the process stands in
            }

            if (!Path.IsPathFullyQualified(typed) && currentFolder is null)
            {
                return Missing();
            }

            full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(typed, currentFolder ?? Path.GetPathRoot(typed)!));
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or IOException)
        {
            return new(null, null, Say("Det ligner ikke en sti.", "That does not look like a path."));
        }

        return look(full) switch
        {
            PathKind.Folder => new(full, null, null),
            PathKind.File => new(Path.GetDirectoryName(full), full, null),
            _ => Missing() with { Missing = full },
        };
    }

    public static string? Parent(string path) => Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(path));

    public static IReadOnlyList<Crumb> Crumbs(string path, IReadOnlyList<KnownFolder> roots)
    {
        var steps = new List<(string Name, string Path)>();
        for (var step = Path.TrimEndingDirectorySeparator(path); step is not null; step = Parent(step))
        {
            var known = roots.FirstOrDefault(root => SamePath(root.Path, step));
            var name = Path.GetFileName(step);
            steps.Add((known?.Name ?? (name.Length > 0 ? name : Path.TrimEndingDirectorySeparator(step).TrimEnd('\\')), step));
        }

        // The steps are now from the inside out, so the first known folder is the nearest one.
        var start = steps.FindIndex(step => roots.Any(root => SamePath(root.Path, step.Path)));
        if (start < 0)
        {
            start = steps.Count - 1;
        }

        return [.. steps.Select((step, i) => new Crumb(step.Name, step.Path, IsAbove: i > start, IsLast: i == 0)).Reverse()];
    }

    /// <summary>"Dokumenter › Studie › P2" instead of the long path.</summary>
    public static string Friendly(string path, IReadOnlyList<KnownFolder> roots) =>
        string.Join(" › ", Crumbs(path, roots).Where(crumb => !crumb.IsAbove).Select(crumb => crumb.Name));

    private static PathTarget Missing() => new(null, null, Say("Den sti findes ikke.", "That path does not exist."));

    public static bool SamePath(string? a, string b) =>
        a is not null && string.Equals(Path.TrimEndingDirectorySeparator(a), Path.TrimEndingDirectorySeparator(b), StringComparison.OrdinalIgnoreCase);
}
