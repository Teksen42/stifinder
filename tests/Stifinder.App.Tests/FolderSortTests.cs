using Stifinder.App.Files;

namespace Stifinder.App.Tests;

public sealed class FolderSortTests
{
    private static readonly DateTime Day = new(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);

    private static FolderItem File(string name, long size = 10, int day = 0) =>
        new(@"C:\x\" + name, name, false, size, Day.AddDays(day));

    private static FolderItem Folder(string name, int day = 0) => new(@"C:\x\" + name, name, true, 0, Day.AddDays(day));

    private static string[] Sorted(FolderSort sort, params FolderItem[] items) => [.. items.Order(sort).Select(item => item.Name)];

    [Fact]
    public void P2_comes_before_P10() =>
        Assert.Equal(["P1", "P2", "P10"], Sorted(FolderSort.Default, Folder("P10"), Folder("P2"), Folder("P1")));

    [Fact]
    public void Folders_come_first_whichever_way_the_list_is_sorted()
    {
        FolderItem[] items = [File("a.txt"), Folder("z"), File("b.txt"), Folder("y")];

        Assert.Equal(["y", "z", "a.txt", "b.txt"], Sorted(new FolderSort(SortColumn.Name, false), items));
        Assert.Equal(["z", "y", "b.txt", "a.txt"], Sorted(new FolderSort(SortColumn.Name, true), items));
    }

    [Fact]
    public void Only_the_heading_the_list_is_sorted_by_says_so()
    {
        var sort = FolderSort.Default.Click(SortColumn.Size);

        Assert.Equal(["", "", "", "Sorteret faldende"], [sort.NameStatus, sort.ModifiedStatus, sort.TypeStatus, sort.SizeStatus]);
        Assert.Equal("Sorteret stigende", sort.Click(SortColumn.Size).SizeStatus);
    }

    [Fact]
    public void Casing_does_not_matter() =>
        Assert.Equal(["alfa.txt", "Beta.txt", "gamma.txt"], Sorted(FolderSort.Default, File("gamma.txt"), File("Beta.txt"), File("alfa.txt")));

    [Fact]
    public void Equal_values_fall_back_to_the_name()
    {
        var sort = new FolderSort(SortColumn.Size, true);

        Assert.Equal(["stor", "a", "b"], Sorted(sort, File("b", 5), File("stor", 9), File("a", 5)));
    }

    [Fact]
    public void Sorts_by_time_and_type()
    {
        Assert.Equal(["ny", "gammel"], Sorted(new FolderSort(SortColumn.Modified, true), File("gammel", day: 1), File("ny", day: 9)));
        Assert.Equal(["b.docx", "a.pdf"], Sorted(new FolderSort(SortColumn.Type, false), File("a.pdf"), File("b.docx")));
    }

    [Fact]
    public void Clicking_the_same_header_turns_it_around_and_a_new_header_starts_the_useful_way()
    {
        var sort = FolderSort.Default;

        sort = sort.Click(SortColumn.Name);
        Assert.True(sort.Descending);
        sort = sort.Click(SortColumn.Modified);
        Assert.Equal(new FolderSort(SortColumn.Modified, true), sort);
        sort = sort.Click(SortColumn.Modified);
        Assert.False(sort.Descending);
        Assert.False(sort.Click(SortColumn.Type).Descending);
        Assert.True(sort.Click(SortColumn.Size).Descending);
    }
}
