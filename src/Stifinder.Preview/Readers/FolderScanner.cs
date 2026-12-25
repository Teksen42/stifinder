using System.Diagnostics;
using System.IO;
using System.IO.Enumeration;
using Stifinder.Core.Windows;
using Stifinder.Preview.Files;

namespace Stifinder.Preview.Readers;

internal sealed record NewFile(string Name, DateTime Modified);

/// <param name="IsCut">There is more than this: the folder is very large, or a part of it is only in OneDrive.</param>
internal sealed record FolderSummary(int Files, int Folders, long Size, int CloudOnlyFiles, IReadOnlyList<NewFile> Newest, bool IsCut);

internal static class FolderScanner
{
    private const int NewestShown = 5;

    /// <summary>Counts what is in the folder and below it. Reads names and sizes only, and opens no file.</summary>
    public static FolderSummary Read(string path, int mostItems, TimeSpan longest, CancellationToken cancellationToken)
    {
        int files = 0, folders = 0, cloudOnly = 0;
        long size = 0;
        var isCut = false;
        var newest = new PriorityQueue<NewFile, DateTime>();
        var watch = Stopwatch.StartNew();
        var items = new FileSystemEnumerable<Item>(
            path,
            (ref entry) => new Item(
                entry.IsDirectory ? "" : entry.FileName.ToString(),
                entry.IsDirectory,
                entry.IsDirectory ? 0 : entry.Length,
                entry.LastWriteTimeUtc.LocalDateTime,
                CloudFiles.IsCloudOnly(entry.Attributes)),
            new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.System })
        {
            ShouldRecursePredicate = (ref entry) => MayEnter(ref entry),
        };
        foreach (var item in items)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (files + folders >= mostItems || watch.Elapsed > longest)
            {
                isCut = true;
                break;
            }

            if (item.IsFolder)
            {
                folders++;
                isCut |= item.IsCloudOnly;
                continue;
            }

            files++;
            size += item.Size;
            cloudOnly += item.IsCloudOnly ? 1 : 0;
            newest.Enqueue(new NewFile(item.Name, item.Modified), item.Modified);
            if (newest.Count > NewestShown)
            {
                newest.Dequeue();
            }
        }

        return new FolderSummary(files, folders, size, cloudOnly, [.. newest.UnorderedItems.OrderByDescending(item => item.Priority).Select(item => item.Element)], isCut);
    }

    private static bool MayEnter(ref FileSystemEntry entry)
    {
        if (CloudFiles.IsCloudOnly(entry.Attributes))
        {
            return false;
        }

        // OneDrive's own folders also carry this mark, but only a real shortcut has a target. It can point back in a ring.
        return !entry.Attributes.HasFlag(FileAttributes.ReparsePoint) || entry.ToFileSystemInfo().LinkTarget is null;
    }

    private readonly record struct Item(string Name, bool IsFolder, long Size, DateTime Modified, bool IsCloudOnly);
}
