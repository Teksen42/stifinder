namespace Stifinder.Core.Windows;

internal enum FileOperation
{
    Copy,
    Move,
    Recycle,
}

/// <param name="Operation">What to do.</param>
/// <param name="Paths">Full paths.</param>
/// <param name="TargetFolder">Where to copy or move to. Null when recycling.</param>
/// <param name="Owner">The window Windows' own dialogs belong to.</param>
/// <param name="Silent">
/// No progress and no error windows: the first problem stops everything. Windows still asks when a name is taken, so only
/// recycling, where that cannot happen, may be silent in the program.
/// </param>
/// <param name="KeepBoth">Gives the copy a new name when the name is taken, instead of asking.</param>
internal sealed record FileOperationRequest(
    FileOperation Operation,
    IReadOnlyList<string> Paths,
    string? TargetFolder = null,
    IntPtr Owner = default,
    bool Silent = false,
    bool KeepBoth = false);

/// <param name="Cancelled">The user stopped it, or skipped some of it, in Windows' own dialogs.</param>
/// <param name="Recycled">The paths Windows has confirmed are in the Recycle Bin.</param>
/// <param name="Reason">Why Windows did not recycle something, when it said so in a way we understand.</param>
internal sealed record FileOperationResult(bool Cancelled, IReadOnlyList<string> Recycled, IOException? Reason = null);

/// <summary>Windows' own copying, moving and recycling. A seam, so the rules around it can be tested without it.</summary>
internal interface IFileOperationEngine
{
    FileOperationResult Run(FileOperationRequest request);
}
