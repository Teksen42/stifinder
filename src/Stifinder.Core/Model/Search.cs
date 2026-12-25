namespace Stifinder.Core.Model;

/// <summary>A word or short phrase in normalized form (see <see cref="Text.TextNormalizer"/>). Weight 1 is what the user typed; synonyms weigh less.</summary>
public sealed record SearchTerm(string Text, double Weight = 1.0);

/// <summary>One thing the user asked for, with the ways it can be written. A file matches the group when any alternative matches.</summary>
public sealed record TermGroup(string Label, IReadOnlyList<SearchTerm> Alternatives)
{
    /// <summary>
    /// The word came after "fra": a folder, a project or whoever sent the file. It helps to find the file, but the file
    /// itself need not mention it.
    /// </summary>
    public bool IsOrigin { get; init; }

    /// <summary>"Projekt", "repo" or "app" next to the name of one. A folder with a project in it need not say so.</summary>
    public bool IsProject { get; init; }
}

public enum SortOrder
{
    Relevance,
    Newest,
    Oldest,
    Largest,
    Smallest,
}

public sealed record SearchQuery(
    string Raw,
    IReadOnlyList<TermGroup> Groups,
    IReadOnlySet<FileKind> Kinds,
    IReadOnlySet<string> Extensions,
    DateTime? FromUtc,
    DateTime? ToUtc,
    string? FolderHint,
    SortOrder Sort)
{
    public static SearchQuery Empty { get; } =
        new("", [], new HashSet<FileKind>(), new HashSet<string>(), null, null, null, SortOrder.Relevance);

    /// <summary>Bytes. Files of exactly this size are included. A folder is as large as everything in it.</summary>
    public long? MinSize { get; init; }

    /// <summary>Bytes, also included. 0 asks for what is empty.</summary>
    public long? MaxSize { get; init; }

    /// <summary>
    /// What the time is called in names, normalized, when it was said with a word: "sommer" and "summer" for "sommerferien".
    /// A folder called "Sommerferie 2026" is from that summer, whenever something was last put in it.
    /// </summary>
    public IReadOnlyList<string> PeriodNames { get; init; } = [];

    /// <summary>"Hvor ligger mine opskrifter" is about many files in one place, so the folder is a better answer than one of them.</summary>
    public bool AsksWhereAll { get; init; }

    public bool HasFilters =>
        Kinds.Count > 0 || Extensions.Count > 0 || FromUtc is not null || ToUtc is not null || FolderHint is not null || MinSize is not null || MaxSize is not null;

    public bool IsEmpty => Groups.Count == 0 && !HasFilters;
}

public readonly record struct TextSpan(int Start, int Length);

public sealed record SearchHit(
    FileEntry Entry,
    double Score,
    IReadOnlyList<TextSpan> NameHighlights,
    string? Snippet,
    IReadOnlyList<TextSpan> SnippetHighlights,
    string Reason)
{
    /// <summary>
    /// How much of the question this file answers, from 0 to 1, or null when it was not measured. Each word counts by how
    /// rare it is: in full when it is in the name as it was written, about half when it is only in the text or in the
    /// folder, a third or less when there is only a related word or a loose part ("håndbog" for "medarbejderhåndbog"), and
    /// nothing when it is missing. A word that means the same, also in English, is as good as the word itself. Missing
    /// words pull the rest down with them. Unlike <see cref="Score"/>, which only puts files in order, it can be compared
    /// between questions.
    /// </summary>
    public double? Fit { get; init; }
}

public sealed record SearchResult(SearchQuery Query, IReadOnlyList<SearchHit> Hits, int TotalMatches, TimeSpan Elapsed)
{
    /// <summary>Below this a file is only the nearest there is.</summary>
    public const double LowestFit = 0.4;

    /// <summary>The <see cref="SearchHit.Fit"/> of the first file. 0 when there are none, null when nothing was asked or it was not measured.</summary>
    public double? BestFit =>
        Hits.Count > 0 ? Hits[0].Fit : Query.IsEmpty && Query.Sort == SortOrder.Relevance ? null : 0;

    /// <summary>
    /// True when the best there is does not answer the question, so it is only honest to say that nothing fits well.
    /// When Claude has picked the first file, it may know better than this.
    /// </summary>
    public bool NothingFits => BestFit < LowestFit;
}

/// <summary>The answer to a question in plain language: local hits first, and Claude's pick on top when it was used.</summary>
public sealed record SmartAnswer(
    SearchResult Result,
    bool UsedAi,
    string? Explanation,
    long? BestFileId,
    string? Notice);
