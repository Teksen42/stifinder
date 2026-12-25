namespace Stifinder.Preview.Content;

/// <summary>Rows can be shorter than the heading. <see cref="IsCut"/> says that the file has more than this.</summary>
/// <param name="HasPositions">The heading is A, B, C and the rows are numbered, as in Excel.</param>
internal sealed record TableSheet(
    string Name,
    IReadOnlyList<string> Header,
    IReadOnlyList<IReadOnlyList<string>> Rows,
    bool HasPositions,
    bool IsCut);
