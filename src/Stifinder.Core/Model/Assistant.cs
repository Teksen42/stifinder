namespace Stifinder.Core.Model;

/// <summary>Claude's reading of a question. All fields are plain words; the search engine normalizes them.</summary>
public sealed record Interpretation(
    IReadOnlyList<IReadOnlyList<string>> Groups,
    IReadOnlyList<FileKind> Kinds,
    IReadOnlyList<string> Extensions,
    DateOnly? From,
    DateOnly? To,
    string? FolderHint,
    SortOrder Sort);

/// <summary>What Claude may see about a file. <see cref="Excerpt"/> is only filled when the user has allowed it.</summary>
public sealed record RankCandidate(long Id, string Name, string Folder, FileKind Kind, DateOnly Modified, string? Excerpt);

public sealed record RankedAnswer(IReadOnlyList<long> OrderedIds, long? BestId, string Explanation);

public sealed record TidyFile(string Name, FileKind Kind, long Size, DateOnly Modified);

/// <summary>Folder name for each file. Files Claude leaves out stay where they are.</summary>
public sealed record TidySuggestion(IReadOnlyList<TidySuggestedMove> Moves, string Summary);

public sealed record TidySuggestedMove(string FileName, string Folder, string Reason);

public enum AssistantError
{
    NoKey,
    InvalidKey,
    NoCredit,
    RateLimited,
    Offline,
    Refused,
    BadAnswer,
    Other,
}

public sealed class AssistantException : Exception
{
    public AssistantException(AssistantError error, string message, Exception? inner = null)
        : base(message, inner) => Error = error;

    public AssistantException() => Error = AssistantError.Other;

    public AssistantException(string message)
        : base(message) => Error = AssistantError.Other;

    public AssistantException(string message, Exception inner)
        : base(message, inner) => Error = AssistantError.Other;

    public AssistantError Error { get; }
}

public interface IAssistant
{
    /// <summary>True when AI is switched on in settings and there is a key.</summary>
    bool IsReady { get; }

    Task<Interpretation> InterpretAsync(string question, DateOnly today, CancellationToken cancellationToken = default);

    Task<RankedAnswer> RankAsync(string question, IReadOnlyList<RankCandidate> candidates, CancellationToken cancellationToken = default);

    Task<TidySuggestion> SuggestTidyAsync(string folderName, IReadOnlyList<TidyFile> files, IReadOnlyList<string> existingFolders, CancellationToken cancellationToken = default);

    /// <summary>One tiny request that shows whether the key works.</summary>
    Task TestAsync(CancellationToken cancellationToken = default);
}
