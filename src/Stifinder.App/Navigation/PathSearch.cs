using System.Diagnostics;
using System.Text.RegularExpressions;
using Stifinder.App.Files;
using Stifinder.Core.Model;

namespace Stifinder.App.Navigation;

/// <summary>
/// Finds the file or folder a path was meant for. When the path is wrong, it finds the ones that look most like it: the
/// path is followed as far as it goes, and from there the names that come nearest. A file with the same name in quite
/// another place comes from the index. Nothing here is sent to Claude.
/// </summary>
internal sealed partial class PathSearch(IFolderSource folders, ISmartSearch search)
{
    private const int MostShown = 8;

    /// <summary>How many folders are followed at the same time when more than one looks right.</summary>
    private const int Tracks = 4;

    /// <summary>What it costs that a folder is missing or extra. A quite different name costs 1.</summary>
    private const double Detour = 0.5;

    /// <summary>The last name is what the user is after, so it counts more than the way there.</summary>
    private const double LastName = 2;

    /// <summary>More than most detours: the same name in another place is a better answer than the folder where the path stops.</summary>
    private const double LastNameMissing = 4;

    /// <summary>Cheap enough for every key press: nothing is looked up.</summary>
    public static bool IsPath(string text) => Read(text) is not null;

    /// <summary>
    /// The file or folder itself with <see cref="SearchHit.Fit"/> 1, or the nearest ones with 0. Null when the text is
    /// not a path after all, but only has a backslash in it.
    /// </summary>
    public SearchResult? Find(string text, CancellationToken cancellationToken = default)
    {
        var clock = Stopwatch.StartNew();
        if (Read(text) is not { } typed)
        {
            return null;
        }

        List<SearchHit> hits = typed.Drive is not null && Item(typed.Full) is { } item
            ? [Hit(item, 1, item.IsFolder ? "Mappen findes" : "Filen findes")]
            : Near(typed, cancellationToken);
        return hits.Count == 0 && typed.Drive is null
            ? null
            : new(SearchQuery.Empty with { Raw = text }, hits, hits.Count, clock.Elapsed);
    }

    /// <summary>The nearest to a whole path that is known to be wrong. Empty for one on the network, where looking around takes too long.</summary>
    public IReadOnlyList<SearchHit> Near(string path, CancellationToken cancellationToken = default) =>
        Read(path) is { Drive: not null } typed ? Near(typed, cancellationToken) : [];

    private List<SearchHit> Near(TypedPath typed, CancellationToken cancellationToken)
    {
        var found = new Dictionary<string, FolderItem>(StringComparer.OrdinalIgnoreCase);
        if (typed.Drive is not null)
        {
            Follow(typed.Drive, typed.Names, found, cancellationToken);
        }

        // The way there may be quite wrong, as when OneDrive has moved the desktop. Then the names are known somewhere else.
        for (var i = typed.Names.Length - 1; i >= 0 && i >= typed.Names.Length - 3; i--)
        {
            var known = Known(typed.Names[i], foldersOnly: i < typed.Names.Length - 1, cancellationToken);
            foreach (var item in known)
            {
                found.TryAdd(item.Path, item);
                Follow(item.Path, typed.Names[(i + 1)..], found, cancellationToken);
            }

            if (known.Count > 0)
            {
                break;
            }
        }

        return
        [
            .. found.Values
                .Select(item => (Item: item, Cost: Cost(typed, NamesIn(item.Path))))
                .OrderBy(near => near.Cost).ThenBy(near => near.Item.Path.Length).ThenBy(near => near.Item.Path, StringComparer.OrdinalIgnoreCase)
                .Take(MostShown)
                .Select(near => Hit(near.Item, typed.Drive is null && near.Cost < 0.01 ? 1 : 0, Reason(typed, near.Item))),
        ];
    }

    /// <summary>Goes down through the folders with the names that look most like the ones that were typed.</summary>
    private void Follow(string start, string[] names, Dictionary<string, FolderItem> found, CancellationToken cancellationToken)
    {
        List<(FolderItem Item, double Likeness)> tracks = [(new(start, "", true, 0, default, false, false), 1)];
        for (var i = 0; i < names.Length; i++)
        {
            var isLast = i == names.Length - 1;
            var next = tracks
                .SelectMany(track => Children(track.Item.Path, cancellationToken)
                    .Where(child => isLast || child.IsFolder)
                    .Select(child => (Item: child, Likeness: track.Likeness * NameLikeness.Of(names[i], child.Name))))
                .Where(child => child.Likeness > 0)
                .OrderByDescending(child => child.Likeness)
                .Take(isLast ? MostShown : Tracks)
                .ToList();

            if (next.Count == 0)
            {
                if (i > 0)
                {
                    Keep(tracks[..1]); // as far as the path goes
                }

                return;
            }

            tracks = next;
        }

        if (names.Length > 0)
        {
            Keep(tracks);
        }

        void Keep(List<(FolderItem Item, double Likeness)> items)
        {
            foreach (var (item, _) in items)
            {
                found.TryAdd(item.Path, item);
            }
        }
    }

    private List<FolderItem> Known(string name, bool foldersOnly, CancellationToken cancellationToken) =>
    [
        .. search.SearchLocal(name, 50, cancellationToken).Hits.Select(hit => hit.Entry)
            .Where(entry => (entry.IsFolder || !foldersOnly) && NameLikeness.Of(name, entry.Name) >= (foldersOnly ? 0.85 : 0.75))
            .Take(foldersOnly ? Tracks : MostShown)
            .Select(entry => new FolderItem(entry.Path, entry.Name, entry.IsFolder, entry.Size, entry.ModifiedUtc, false, false)),
    ];

    private FolderItem? Item(string path)
    {
        var kind = folders.Look(path);
        return kind == PathKind.Missing ? null
            : (Path.GetDirectoryName(path) is { } parent ? Children(parent, default).FirstOrDefault(item => PathText.SamePath(item.Path, path)) : null)
                ?? new(path, Path.GetFileName(path) is { Length: > 0 } name ? name : path, kind == PathKind.Folder, 0, default, false, false);
    }

    private IReadOnlyList<FolderItem> Children(string folder, CancellationToken cancellationToken)
    {
        try
        {
            return folders.Read(folder, cancellationToken);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>What it takes to turn the typed path into the other: names that are changed, left out or put in.</summary>
    private static double Cost(TypedPath typed, string[] names)
    {
        var costs = new double[typed.Names.Length + 1, names.Length + 1];
        for (var i = 0; i <= typed.Names.Length; i++)
        {
            var (weight, missing) = i == typed.Names.Length ? (LastName, LastNameMissing) : (1, 0.75);
            for (var j = 0; j <= names.Length; j++)
            {
                if (i == 0)
                {
                    costs[i, j] = typed.Drive is null ? 0 : j * Detour; // "Studie\P2" does not say where it begins
                    continue;
                }

                var leftOut = costs[i - 1, j] + missing;
                costs[i, j] = j == 0 ? leftOut : Math.Min(
                    costs[i - 1, j - 1] + (weight * (1 - NameLikeness.Of(typed.Names[i - 1], names[j - 1]))),
                    Math.Min(leftOut, costs[i, j - 1] + Detour));
            }
        }

        return costs[typed.Names.Length, names.Length];
    }

    private static string Reason(TypedPath typed, FolderItem item) =>
        NameLikeness.Of(typed.Names[^1], item.Name) switch
        {
            0 => "Så langt findes stien",
            1 => "Samme navn",
            _ => "Næsten samme navn",
        };

    private static SearchHit Hit(FolderItem item, double fit, string reason) => new(
        new FileEntry(
            Id(item.Path), item.Path, item.Name, Path.GetDirectoryName(item.Path) ?? item.Path, item.IsFolder ? "" : Path.GetExtension(item.Name).TrimStart('.').ToLowerInvariant(),
            item.IsFolder ? FileKind.Folder : FileKinds.FromExtension(Path.GetExtension(item.Name)), item.Size, item.ModifiedUtc, item.ModifiedUtc, ContentState.NotApplicable),
        fit, [], null, [], reason)
    { Fit = fit };

    /// <summary>The same for the same path, so a row stays the same row while the user types. Below zero, where the index has none.</summary>
    private static long Id(string path) => -1 - (long)(uint)StringComparer.OrdinalIgnoreCase.GetHashCode(path);

    private static string[] NamesIn(string path) =>
        path[(Path.GetPathRoot(path)?.Length ?? 0)..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);

    /// <summary>
    /// The text as a path, or null when it is something else. A path on the network is something else here: Windows sends
    /// the user's name to the other computer as soon as it is looked up, and a pasted text must not cause that by itself.
    /// </summary>
    private static TypedPath? Read(string text)
    {
        var typed = text.Trim().Trim('"').Trim();
        try
        {
            if (typed.StartsWith("file:", StringComparison.OrdinalIgnoreCase) && Uri.TryCreate(typed, UriKind.Absolute, out var uri))
            {
                typed = uri.LocalPath;
            }

            typed = Environment.ExpandEnvironmentVariables(typed);
            if (WithDrive().IsMatch(typed))
            {
                var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(typed));
                return new(Path.GetPathRoot(full), full, NamesIn(full));
            }

            return PartOfPath().IsMatch(typed) ? new(null, typed, NamesIn(typed)) : null;
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or IOException)
        {
            return null;
        }
    }

    [GeneratedRegex(@"^[A-Za-z]:[\\/]")]
    private static partial Regex WithDrive();

    /// <summary>Studie\P2, but not \\server and not a pattern.</summary>
    [GeneratedRegex(@"^\\?[^\\/:*?""<>|]+\\[^/:*?""<>|]*[^\\/:*?""<>|]\\?$")]
    private static partial Regex PartOfPath();

    /// <param name="Drive">"C:\", or null when the text begins in the middle of a path.</param>
    /// <param name="Names">The folders on the way, and the last name.</param>
    private sealed record TypedPath(string? Drive, string Full, string[] Names);
}
