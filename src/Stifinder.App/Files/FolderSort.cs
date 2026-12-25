using System.Globalization;
using System.Runtime.InteropServices;
using Stifinder.App.Text;
using static Stifinder.Core.Text.Speech;

namespace Stifinder.App.Files;

internal enum SortColumn
{
    Name,
    Modified,
    Type,
    Size,
}

/// <summary>How a folder is sorted. Folders always come first, and equal items follow their name.</summary>
internal sealed partial record FolderSort(SortColumn Column, bool Descending) : IComparer<FolderItem>
{
    public static FolderSort Default { get; } = new(SortColumn.Name, false);

    // What a screen reader says about each heading. The arrow shows the same.

    public string NameStatus => StatusOf(SortColumn.Name);

    public string ModifiedStatus => StatusOf(SortColumn.Modified);

    public string TypeStatus => StatusOf(SortColumn.Type);

    public string SizeStatus => StatusOf(SortColumn.Size);

    /// <summary>The next sorting after a click on a header. Time and size start with the newest and the largest.</summary>
    public FolderSort Click(SortColumn column) => column == Column
        ? this with { Descending = !Descending }
        : new(column, Descending: column is SortColumn.Modified or SortColumn.Size);

    private string StatusOf(SortColumn column) => column != Column ? "" : Descending ? Say("Sorteret faldende", "Sorted descending") : Say("Sorteret stigende", "Sorted ascending");

    public int Compare(FolderItem? x, FolderItem? y)
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);
        if (x.IsFolder != y.IsFolder)
        {
            return x.IsFolder ? -1 : 1;
        }

        var order = Column switch
        {
            SortColumn.Modified => x.ModifiedUtc.CompareTo(y.ModifiedUtc),
            SortColumn.Size => x.Size.CompareTo(y.Size),
            SortColumn.Type => Culture.CompareInfo.Compare(x.TypeText, y.TypeText, CompareOptions.IgnoreCase),
            _ => ByName(x.Name, y.Name),
        };
        if (order != 0)
        {
            return Descending ? -order : order;
        }

        return ByName(x.Name, y.Name);
    }

    // Windows' own comparison, so the order is the one the user knows: "P2" before "P10".
    private static int ByName(string a, string b)
    {
        var order = StrCmpLogicalW(a, b);
        return order != 0 ? order : string.CompareOrdinal(a, b);
    }

    [LibraryImport("shlwapi.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int StrCmpLogicalW(string a, string b);
}
