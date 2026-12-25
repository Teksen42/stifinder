using System.IO.Enumeration;
using Stifinder.Core.Windows;

namespace Stifinder.Core.Indexing;

/// <summary>A file or folder as it is on the disk right now.</summary>
/// <param name="InProject">Lies in a folder with code. Pictures there are icons and assets, not something to read text in.</param>
internal sealed record ScannedItem(
    string Path,
    string Name,
    string Directory,
    bool IsFolder,
    long Size,
    DateTime ModifiedUtc,
    DateTime CreatedUtc,
    bool IsCloudOnly,
    bool InProject);

/// <param name="Unreadable">Folders Windows would not list. What the index knew below them is kept.</param>
internal sealed record ScanResult(IReadOnlyList<ScannedItem> Items, IReadOnlyList<string> Unreadable);

/// <summary>Walks folders. Reads only what the folders themselves say, and never opens a file.</summary>
internal static class FolderScanner
{
    private static readonly EnumerationOptions Everything = new()
    {
        AttributesToSkip = 0,
        IgnoreInaccessible = false,
        RecurseSubdirectories = false,
        ReturnSpecialDirectories = false,
        BufferSize = 32 * 1024,
    };

    private readonly record struct RawEntry(string Name, FileAttributes Attributes, long Size, DateTime ModifiedUtc, DateTime CreatedUtc);

    private readonly record struct Visit(string Path, ScannedItem? Item, bool InProject);

    /// <summary>Everything below the roots, but not the roots themselves.</summary>
    /// <param name="found">Called now and then with what has been found since last time.</param>
    public static ScanResult Scan(IEnumerable<string> roots, ScanRules rules, CancellationToken cancellationToken, Action<IReadOnlyList<ScannedItem>>? found = null)
    {
        var items = new List<ScannedItem>();
        var unreadable = new List<string>();
        var pending = new Stack<Visit>();
        foreach (var root in roots.Where(root => !rules.IsExcluded(root) && Directory.Exists(root)))
        {
            pending.Push(new Visit(root, null, InProject: false));
        }

        Walk(pending, rules, items, unreadable, found, cancellationToken);
        return new ScanResult(items, unreadable);
    }

    /// <summary>A folder that has just appeared, with everything below it.</summary>
    public static ScanResult ScanBelow(ScannedItem folder, ScanRules rules, CancellationToken cancellationToken)
    {
        var items = new List<ScannedItem>();
        var unreadable = new List<string>();
        var pending = new Stack<Visit>();
        pending.Push(new Visit(folder.Path, folder, folder.InProject));
        Walk(pending, rules, items, unreadable, null, cancellationToken);
        return new ScanResult(items, unreadable);
    }

    /// <summary>One path, or null when it is gone, is a link or is of a kind the index leaves out.</summary>
    public static ScannedItem? Look(string path, bool inProject)
    {
        if (NativeFiles.Facts(path) is not { } facts || ReparseTag.IsLink(facts.ReparseTag))
        {
            return null;
        }

        var isFolder = facts.Attributes.HasFlag(FileAttributes.Directory);
        if (isFolder ? ScanRules.IsHiddenSystem(facts.Attributes) : ScanRules.SkipsFile(facts.Name, facts.Attributes))
        {
            return null;
        }

        var directory = Path.GetDirectoryName(path) ?? "";
        return new ScannedItem(Path.Combine(directory, facts.Name), facts.Name, directory, isFolder, isFolder ? 0 : facts.Size,
            facts.ModifiedUtc, facts.CreatedUtc, !isFolder && CloudFiles.IsCloudOnly(facts.Attributes), inProject);
    }

    private static void Walk(
        Stack<Visit> pending, ScanRules rules, List<ScannedItem> items, List<string> unreadable,
        Action<IReadOnlyList<ScannedItem>>? found, CancellationToken cancellationToken)
    {
        const int ReportEvery = 2000;
        var reported = 0;
        var entries = new List<RawEntry>();
        while (pending.TryPop(out var visit))
        {
            cancellationToken.ThrowIfCancellationRequested();
            entries.Clear();
            try
            {
                entries.AddRange(List(visit.Path));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                if (e is DirectoryNotFoundException)
                {
                    continue; // deleted while we were on our way
                }

                unreadable.Add(visit.Path);
                entries.Clear();
            }

            if (entries.Exists(entry => entry.Name.Equals(ScanRules.PythonEnvironmentFile, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            if (visit.Item is not null)
            {
                items.Add(visit.Item);
            }

            var hasProjectFile = entries.Exists(entry => ScanRules.IsProjectFile(entry.Name));
            var inProject = visit.InProject || (hasProjectFile && visit.Item is not null);
            foreach (var entry in entries)
            {
                Add(visit.Path, entry, hasProjectFile, inProject);
            }

            if (found is not null && items.Count - reported >= ReportEvery)
            {
                found(items.GetRange(reported, items.Count - reported));
                reported = items.Count;
            }
        }

        if (found is not null && items.Count > reported)
        {
            found(items.GetRange(reported, items.Count - reported));
        }

        void Add(string folder, RawEntry entry, bool hasProjectFile, bool inProject)
        {
            var isFolder = entry.Attributes.HasFlag(FileAttributes.Directory);
            if (isFolder
                ? ScanRules.IsHiddenSystem(entry.Attributes) || ScanRules.IsToolFolder(entry.Name) || ScanRules.IsBuildOutput(entry.Name, hasProjectFile, inProject)
                : ScanRules.SkipsFile(entry.Name, entry.Attributes))
            {
                return;
            }

            var path = Path.Join(folder, entry.Name);
            if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint) && IsLink(path))
            {
                return;
            }

            if (isFolder && rules.IsExcluded(path))
            {
                return;
            }

            var item = new ScannedItem(path, entry.Name, folder, isFolder, entry.Size, entry.ModifiedUtc, entry.CreatedUtc,
                !isFolder && CloudFiles.IsCloudOnly(entry.Attributes), inProject);
            if (isFolder)
            {
                pending.Push(new Visit(path, item, inProject));
            }
            else
            {
                items.Add(item);
            }
        }
    }

    /// <summary>OneDrive marks its files as reparse points too, so the tag decides. When Windows will not say, it is not followed.</summary>
    private static bool IsLink(string path) => NativeFiles.Facts(path) is not { } facts || ReparseTag.IsLink(facts.ReparseTag);

    private static FileSystemEnumerable<RawEntry> List(string folder) => new(
        folder,
        (ref FileSystemEntry entry) => new RawEntry(
            entry.FileName.ToString(),
            entry.Attributes,
            entry.IsDirectory ? 0 : entry.Length,
            entry.LastWriteTimeUtc.UtcDateTime,
            entry.CreationTimeUtc.UtcDateTime),
        Everything);
}
