namespace Stifinder.Core.Model;

public enum TidyAction
{
    Move,

    /// <summary>To the Recycle Bin. Never a permanent delete.</summary>
    Recycle,
}

/// <summary>One suggestion. <see cref="TargetFolder"/> is a folder name relative to the plan's root and is null for <see cref="TidyAction.Recycle"/>.</summary>
public sealed record TidyItem(string SourcePath, TidyAction Action, string? TargetFolder, string Reason, bool SelectedByDefault);

/// <summary>A suggestion the user approves item by item. When <see cref="Refusal"/> is set there are no items, and the text says why.</summary>
public sealed record TidyPlan(string Root, IReadOnlyList<TidyItem> Items, bool UsedAi, string? Summary, string? Refusal, string? Notice);

public sealed record TidyFailure(string Path, string Message);

public sealed record TidyOutcome(string JournalId, int Moved, int Recycled, IReadOnlyList<TidyFailure> Failures);

public sealed record TidyHistoryItem(string JournalId, string Root, DateTime TimeUtc, int Moved, int Recycled, bool Undone);

public sealed record UndoOutcome(int Restored, IReadOnlyList<TidyFailure> Failures);
