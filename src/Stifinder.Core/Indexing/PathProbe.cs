namespace Stifinder.Core.Indexing;

/// <summary>
/// Judges single paths by the same rules as a full scan, for changes reported by Windows. Remembers what it has
/// learned about the folders, so it is made anew for each batch of changes.
/// </summary>
internal sealed class PathProbe(string root, ScanRules rules)
{
    private readonly Dictionary<string, FolderFacts> _folders = new(StringComparer.OrdinalIgnoreCase);

    private readonly record struct FolderFacts(bool IsIncluded, bool HasProjectFile, bool InProject);

    public string Root => root;

    /// <summary>Quick answer from the name alone, before anything is looked up on the disk.</summary>
    public static bool IsInToolFolder(string path, string root)
    {
        var rest = path.AsSpan(Math.Min(path.Length, root.Length));
        foreach (var part in rest.Split(Path.DirectorySeparatorChar))
        {
            if (ScanRules.IsToolFolder(rest[part]))
            {
                return true;
            }
        }

        return false;
    }

    public bool IsIncluded(string path, out bool inProject)
    {
        inProject = false;
        if (!PathText.IsUnder(path, root) || rules.IsExcluded(path) || IsInToolFolder(path, root) || Path.GetDirectoryName(path) is not { } folder)
        {
            return false;
        }

        var parent = Look(folder);
        inProject = parent.InProject;
        var name = Path.GetFileName(path);
        return parent.IsIncluded && !ScanRules.SkipsFile(name, default) &&
            !(ScanRules.IsBuildOutput(name, parent.HasProjectFile, parent.InProject) && Directory.Exists(path));
    }

    private FolderFacts Look(string folder)
    {
        if (_folders.TryGetValue(folder, out var known))
        {
            return known;
        }

        var hasProjectFile = false;
        var isEnvironment = false;
        try
        {
            foreach (var entry in Directory.EnumerateFileSystemEntries(folder))
            {
                var name = Path.GetFileName(entry);
                hasProjectFile |= ScanRules.IsProjectFile(name);
                isEnvironment |= name.Equals(ScanRules.PythonEnvironmentFile, StringComparison.OrdinalIgnoreCase);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Gone or closed. The names above it still count.
        }

        FolderFacts facts;
        if (folder.Length <= root.Length)
        {
            facts = new FolderFacts(!isEnvironment, hasProjectFile, InProject: false);
        }
        else
        {
            var parent = Look(Path.GetDirectoryName(folder)!);
            facts = new FolderFacts(
                parent.IsIncluded && !isEnvironment && !ScanRules.IsBuildOutput(Path.GetFileName(folder), parent.HasProjectFile, parent.InProject),
                hasProjectFile,
                parent.InProject || hasProjectFile);
        }

        _folders[folder] = facts;
        return facts;
    }
}
