using System.Collections.ObjectModel;
using System.Collections.Specialized;
using Stifinder.App.ViewModels;

namespace Stifinder.App.Tests;

public sealed class CollectionSyncTests
{
    private sealed class Row(string key, int value)
    {
        public string Key { get; } = key;

        public int Value { get; set; } = value;
    }

    private static ObservableCollection<Row> Rows(params string[] keys) => [.. keys.Select(key => new Row(key, 0))];

    private static void Sync(ObservableCollection<Row> rows, params (string Key, int Value)[] target) =>
        CollectionSync.Apply(rows, target, row => row.Key, item => item.Key, item => new Row(item.Key, item.Value), (row, item) => row.Value = item.Value);

    [Fact]
    public void Ends_up_in_the_order_of_the_target()
    {
        var rows = Rows("a", "b", "c", "d");

        Sync(rows, ("d", 1), ("b", 2), ("x", 3), ("a", 4));

        Assert.Equal(["d", "b", "x", "a"], rows.Select(row => row.Key));
        Assert.Equal([1, 2, 3, 4], rows.Select(row => row.Value));
    }

    [Fact]
    public void Rows_that_stay_are_the_same_objects_so_the_list_does_not_flicker()
    {
        var rows = Rows("a", "b", "c");
        var b = rows[1];

        Sync(rows, ("b", 7), ("c", 8));

        Assert.Same(b, rows[0]);
        Assert.Equal(7, b.Value);
    }

    [Fact]
    public void Nothing_is_announced_when_nothing_has_changed()
    {
        var rows = Rows("a", "b", "c");
        var changes = new List<NotifyCollectionChangedAction>();
        rows.CollectionChanged += (_, e) => changes.Add(e.Action);

        Sync(rows, ("a", 1), ("b", 1), ("c", 1));

        Assert.Empty(changes);
    }

    [Fact]
    public void One_row_that_moves_is_one_change_in_a_long_list()
    {
        var keys = Enumerable.Range(0, 1000).Select(i => $"r{i}").ToArray();
        var rows = Rows(keys);
        var changes = 0;
        rows.CollectionChanged += (_, _) => changes++;

        Sync(rows, [.. keys.Skip(1).Append("r0").Select(key => (key, 1))]);
        Sync(rows, [.. keys.Select(key => (key, 1))]);

        Assert.Equal(keys, rows.Select(row => row.Key));
        Assert.Equal(2, changes);
    }

    [Fact]
    public void Random_lists_always_match()
    {
        var random = new Random(7);
        var rows = Rows();
        for (var round = 0; round < 200; round++)
        {
            var target = Enumerable.Range(0, 30).Where(_ => random.Next(2) == 0).OrderBy(_ => random.Next()).Select(i => ($"r{i}", round)).ToArray();
            Sync(rows, target);
            Assert.Equal(target.Select(t => t.Item1), rows.Select(row => row.Key));
            Assert.All(rows, row => Assert.Equal(round, row.Value));
        }
    }
}
