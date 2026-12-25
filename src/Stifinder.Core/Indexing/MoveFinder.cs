namespace Stifinder.Core.Indexing;

/// <summary>
/// Finds out which of the new files are old ones in a new place. Windows tells about a rename, but a move to another
/// folder looks like one file gone and another one made. The times and the size stay the same, and they are
/// exact to a ten-millionth of a second.
/// </summary>
internal static class MoveFinder
{
    /// <summary>Takes the pairs out of the two sets and returns them.</summary>
    public static List<(IndexedFile File, ScannedItem Item)> TakePairs(
        HashSet<IndexedFile> gone, HashSet<ScannedItem> added, IReadOnlyList<(string Old, string New)> renames)
    {
        var pairs = new List<(IndexedFile, ScannedItem)>();
        if (gone.Count == 0 || added.Count == 0)
        {
            return pairs;
        }

        if (renames.Count > 0)
        {
            PairRenamed(gone, added, renames, pairs);
        }

        // The strictest first, so a copy with the same times does not get in the way of the right one. When a folder was
        // changed says nothing: Windows moves that time along with the files in it, and writes it down when it feels like it.
        PairAlike(gone, added, pairs,
            file => (file.Entry.IsFolder, file.Entry.Name.ToUpperInvariant(), file.Entry.Size, file.Entry.IsFolder ? default : file.Entry.ModifiedUtc, file.Entry.CreatedUtc),
            item => (item.IsFolder, item.Name.ToUpperInvariant(), item.Size, item.IsFolder ? default : item.ModifiedUtc, item.CreatedUtc));
        PairAlike(gone, added, pairs,
            file => (file.Entry.IsFolder, Path.GetExtension(file.Entry.Name).ToUpperInvariant(), file.Entry.Size, file.Entry.IsFolder ? default : file.Entry.ModifiedUtc, file.Entry.CreatedUtc),
            item => (item.IsFolder, Path.GetExtension(item.Name).ToUpperInvariant(), item.Size, item.IsFolder ? default : item.ModifiedUtc, item.CreatedUtc));
        return pairs;
    }

    private static void PairRenamed(
        HashSet<IndexedFile> gone, HashSet<ScannedItem> added, IReadOnlyList<(string Old, string New)> renames, List<(IndexedFile, ScannedItem)> pairs)
    {
        var byPath = added.ToDictionary(item => item.Path, StringComparer.OrdinalIgnoreCase);
        foreach (var file in gone.ToList())
        {
            var path = file.Entry.Path;
            foreach (var (oldPath, newPath) in renames)
            {
                if (PathText.IsAtOrUnder(path, oldPath))
                {
                    path = newPath + path[oldPath.Length..];
                }
            }

            if (byPath.TryGetValue(path, out var item) && item.IsFolder == file.Entry.IsFolder && added.Remove(item))
            {
                gone.Remove(file);
                pairs.Add((file, item));
            }
        }
    }

    /// <summary>Pairs those where the facts fit exactly one on each side.</summary>
    private static void PairAlike<TKey>(
        HashSet<IndexedFile> gone, HashSet<ScannedItem> added, List<(IndexedFile, ScannedItem)> pairs, Func<IndexedFile, TKey> factsOfOld, Func<ScannedItem, TKey> factsOfNew)
        where TKey : notnull
    {
        if (gone.Count == 0 || added.Count == 0)
        {
            return;
        }

        var candidates = added.GroupBy(factsOfNew).Where(group => group.Count() == 1).ToDictionary(group => group.Key, group => group.First());
        foreach (var group in gone.GroupBy(factsOfOld).ToList())
        {
            if (group.Count() == 1 && candidates.TryGetValue(group.Key, out var item))
            {
                gone.Remove(group.First());
                added.Remove(item);
                pairs.Add((group.First(), item));
            }
        }
    }
}
