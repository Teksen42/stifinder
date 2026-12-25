using Stifinder.Core.Model;

namespace Stifinder.Core.Windows;

/// <summary>Finds the folders with code in the index. A project inside another one is part of the outer one.</summary>
public sealed class Projects : IProjects
{
    // When a folder has files for several kinds, the first one here is the best description.
    private static readonly ProjectKind[] Priority =
        [ProjectKind.Mobile, ProjectKind.DotNet, ProjectKind.Java, ProjectKind.Python, ProjectKind.JavaScript];

    private static readonly Dictionary<string, ProjectKind> Languages = new(StringComparer.Ordinal)
    {
        ["cs"] = ProjectKind.DotNet,
        ["java"] = ProjectKind.Java,
        ["kt"] = ProjectKind.Java,
        ["js"] = ProjectKind.JavaScript,
        ["jsx"] = ProjectKind.JavaScript,
        ["ts"] = ProjectKind.JavaScript,
        ["tsx"] = ProjectKind.JavaScript,
        ["vue"] = ProjectKind.JavaScript,
        ["svelte"] = ProjectKind.JavaScript,
        ["py"] = ProjectKind.Python,
        ["ipynb"] = ProjectKind.Python,
        ["dart"] = ProjectKind.Mobile,
        ["swift"] = ProjectKind.Mobile,
    };

    private readonly IFileIndex _index;
    private readonly IReadOnlySet<string> _usersOwnFolders;
    private readonly Func<string, bool> _hasGitOnDisk;
    private readonly Dictionary<string, (DateTime Modified, bool HasGit)> _asked = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock _gate = new();
    private IReadOnlyList<ProjectInfo>? _projects;
    private int _version;

    public Projects(IFileIndex index)
        : this(index, ProjectMarkers.UsersOwnFolders(), folder => Path.Exists(Path.Combine(folder, ".git")))
    {
    }

    internal Projects(IFileIndex index, IEnumerable<string> usersOwnFolders, Func<string, bool> hasGitOnDisk)
    {
        _index = index;
        _usersOwnFolders = ProjectMarkers.AsSet(usersOwnFolders);
        _hasGitOnDisk = hasGitOnDisk;
    }

    public IReadOnlyList<ProjectInfo> Recent(int limit = 12)
    {
        lock (_gate)
        {
            // Read before the snapshot: a change in between then gives one search too many, never an old answer.
            var version = _index.Version;
            if (_projects is null || _version != version)
            {
                _projects = Find(_index.Snapshot());
                _version = version;
            }

            return [.. _projects.Take(limit)];
        }
    }

    private List<ProjectInfo> Find(IReadOnlyList<FileEntry> entries)
    {
        var folders = new Dictionary<string, DateTime?>(StringComparer.OrdinalIgnoreCase);
        var candidates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in entries)
        {
            if (entry.IsFolder)
            {
                folders[entry.Path] = entry.ModifiedUtc;
            }

            // The top folders of the index may not be entries themselves.
            folders.TryAdd(entry.Directory, null);
            if (MakesProject(entry.Name) && CanBeProject(entry.Directory))
            {
                candidates.Add(entry.Directory);
            }
        }

        AddGitFoldersOnDisk(folders, candidates);

        var owners = new OwnerLookup(candidates);
        var found = candidates
            .Where(folder => folder.Equals(owners.Of(folder), StringComparison.OrdinalIgnoreCase))
            .ToDictionary(folder => folder, _ => new Findings(), StringComparer.OrdinalIgnoreCase);
        foreach (var entry in entries)
        {
            if (owners.Of(entry.Directory) is { } owner)
            {
                found[owner].Add(entry, owner);
            }
        }

        return
        [
            .. found
                .Select(pair => new ProjectInfo(pair.Key, Path.GetFileName(pair.Key), pair.Value.Kind(), pair.Value.Newest(folders.GetValueOrDefault(pair.Key))))
                .OrderByDescending(project => project.LastChangedUtc)
                .ThenBy(project => project.Name, StringComparer.CurrentCultureIgnoreCase),
        ];
    }

    /// <summary>
    /// The index may leave .git out, so the disk is asked about folders that are not in a project already. The answer
    /// is kept until the folder changes, because this runs again after every change in the index.
    /// </summary>
    private void AddGitFoldersOnDisk(Dictionary<string, DateTime?> folders, HashSet<string> candidates)
    {
        var owners = new OwnerLookup([.. candidates]);
        foreach (var (folder, modified) in folders)
        {
            if (owners.Of(folder) is not null || !CanBeProject(folder))
            {
                continue;
            }

            if (modified is null || !_asked.TryGetValue(folder, out var asked) || asked.Modified != modified)
            {
                asked = (modified ?? default, _hasGitOnDisk(folder));
                _asked[folder] = asked;
            }

            if (asked.HasGit)
            {
                candidates.Add(folder);
            }
        }
    }

    private bool CanBeProject(string folder) =>
        !ProjectMarkers.IsTooBroad(folder, _usersOwnFolders) &&
        !folder.Contains(@"\.", StringComparison.Ordinal) &&
        !(folder + '\\').Contains(@"\node_modules\", StringComparison.OrdinalIgnoreCase);

    private static bool MakesProject(string name) =>
        ProjectMarkers.IsMarker(name) || HintFrom(name) is not null && !name.Equals("AndroidManifest.xml", StringComparison.OrdinalIgnoreCase);

    /// <summary>Files that tell the kind of project, besides the ones that make an editor open the folder.</summary>
    private static ProjectKind? HintFrom(string name) => Path.GetExtension(name).ToLowerInvariant() switch
    {
        ".csproj" or ".fsproj" or ".vbproj" => ProjectKind.DotNet,
        ".xcodeproj" => ProjectKind.Mobile,
        ".yaml" when name.Equals("pubspec.yaml", StringComparison.OrdinalIgnoreCase) => ProjectKind.Mobile,
        ".json" when name.Equals("eas.json", StringComparison.OrdinalIgnoreCase) => ProjectKind.Mobile,
        ".xml" when name.Equals("AndroidManifest.xml", StringComparison.OrdinalIgnoreCase) => ProjectKind.Mobile,
        _ => null,
    };

    /// <summary>The outermost project a folder lies in. Remembers the answer for every folder on the way up.</summary>
    private sealed class OwnerLookup(HashSet<string> projects)
    {
        private readonly Dictionary<string, string?> _owners = new(StringComparer.OrdinalIgnoreCase);

        public string? Of(string folder)
        {
            if (!_owners.TryGetValue(folder, out var owner))
            {
                var parent = Path.GetDirectoryName(folder);
                owner = (parent is null ? null : Of(parent)) ?? (projects.Contains(folder) ? folder : null);
                _owners.Add(folder, owner);
            }

            return owner;
        }
    }

    /// <summary>What the files in one project say about it.</summary>
    private sealed class Findings
    {
        private readonly Dictionary<ProjectKind, int> _languages = [];
        private DateTime? _newest;
        private ProjectKind? _kind;
        private int _distance;
        private bool _android;

        public void Add(FileEntry entry, string root)
        {
            if (!entry.IsFolder && (_newest is null || entry.ModifiedUtc > _newest))
            {
                _newest = entry.ModifiedUtc;
            }

            _android |= entry.Name.Equals("AndroidManifest.xml", StringComparison.OrdinalIgnoreCase);
            var kind = HintFrom(entry.Name) ?? ProjectMarkers.KindOf(entry.Name);
            if (kind is { } said and not ProjectKind.Other)
            {
                var distance = entry.Directory.AsSpan(root.Length).Count(Path.DirectorySeparatorChar);
                if (_kind is null || distance < _distance || (distance == _distance && Rank(said) < Rank(_kind.Value)))
                {
                    (_kind, _distance) = (said, distance);
                }
            }

            if (Languages.TryGetValue(entry.Extension, out var language))
            {
                _languages[language] = _languages.GetValueOrDefault(language) + 1;
            }
        }

        public DateTime Newest(DateTime? folderModified) => _newest ?? folderModified ?? DateTime.UnixEpoch;

        public ProjectKind Kind() =>
            _kind is ProjectKind.Java && _android ? ProjectKind.Mobile
            : _kind ?? (_languages.Count == 0 ? ProjectKind.Other : _languages.MinBy(pair => (-pair.Value, Rank(pair.Key))).Key);

        private static int Rank(ProjectKind kind) => Array.IndexOf(Priority, kind);
    }
}
