namespace Stifinder.Core.Search;

/// <summary>Parts of a question that have been understood are blanked out, so the rest can be read on its own.</summary>
internal static class QueryText
{
    /// <summary>Stands where words were taken out. It is not a space, so words on each side are not read as neighbours.</summary>
    public const char Barrier = '|';

    public static string Blank(int length) => new(Barrier, length);

    public static string Blank(string text, int start, int length) =>
        string.Concat(text.AsSpan(0, start), Blank(length), text.AsSpan(start + length));
}
