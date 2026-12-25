namespace Stifinder.Core.Model;

public sealed record IndexProgress(int FilesSeen, int ContentDone, int ContentTotal, bool IsRunning, DateTime? LastFullScanUtc);

/// <summary>Read side of the index. Safe to call from any thread while the indexer writes.</summary>
public interface IFileIndex
{
    /// <summary>All files and folders as one immutable list, held in memory so names can be searched on every key press.</summary>
    IReadOnlyList<FileEntry> Snapshot();

    /// <summary>Goes up every time <see cref="Snapshot"/> or the text of a file changes.</summary>
    int Version { get; }

    /// <summary>
    /// Full-text search. Terms are normalized; a term with spaces is a phrase, and a term of at least four
    /// characters also matches words that begin with it. Returns file id to score, where 1 is the best hit and 0 the worst.
    /// </summary>
    IReadOnlyDictionary<long, double> SearchContent(IReadOnlyCollection<string> normalizedTerms, int limit = 2000);

    /// <summary>The text of a file with CPR numbers masked, or null when there is none.</summary>
    string? GetText(long fileId);

    FileEntry? Find(string path);

    IndexProgress Progress { get; }

    event EventHandler? Changed;
}
