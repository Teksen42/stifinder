namespace Stifinder.Core.Model;

/// <summary>A word or short phrase in normalized form (see <see cref="Text.TextNormalizer"/>). Weight 1 is what the user typed; synonyms weigh less.</summary>
public sealed record SearchTerm(string Text, double Weight = 1.0);

/// <summary>One thing the user asked for, with the ways it can be written. A file matches the group when any alternative matches.</summary>
public sealed record TermGroup(string Label, IReadOnlyList<SearchTerm> Alternatives);

public enum SortOrder
{
    Relevance,
    Newest,
    Oldest,
    Largest,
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

    public bool HasFilters => Kinds.Count > 0 || Extensions.Count > 0 || FromUtc is not null || ToUtc is not null || FolderHint is not null;

    public bool IsEmpty => Groups.Count == 0 && !HasFilters;
}

public readonly record struct TextSpan(int Start, int Length);

public sealed record SearchHit(
    FileEntry Entry,
    double Score,
    IReadOnlyList<TextSpan> NameHighlights,
    string? Snippet,
    IReadOnlyList<TextSpan> SnippetHighlights,
    string Reason);

public sealed record SearchResult(SearchQuery Query, IReadOnlyList<SearchHit> Hits, int TotalMatches, TimeSpan Elapsed);

/// <summary>The answer to a question in plain language: local hits first, and Claude's pick on top when it was used.</summary>
public sealed record SmartAnswer(
    SearchResult Result,
    bool UsedAi,
    string? Explanation,
    long? BestFileId,
    string? Notice);
