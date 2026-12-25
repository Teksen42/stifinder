using System.Collections.ObjectModel;

namespace Stifinder.App.ViewModels;

internal static class CollectionSync
{
    /// <summary>
    /// Changes a list on screen into another with as few steps as possible. Rows that stay are the same objects,
    /// so nothing flickers and the selection survives.
    /// </summary>
    public static void Apply<TRow, TItem, TKey>(
        ObservableCollection<TRow> rows,
        IReadOnlyList<TItem> target,
        Func<TRow, TKey> rowKey,
        Func<TItem, TKey> itemKey,
        Func<TItem, TRow> create,
        Action<TRow, TItem> update,
        IEqualityComparer<TKey>? comparer = null)
        where TKey : notnull
    {
        comparer ??= EqualityComparer<TKey>.Default;
        var wanted = new HashSet<TKey>(target.Select(itemKey), comparer);
        for (var i = rows.Count - 1; i >= 0; i--)
        {
            if (!wanted.Contains(rowKey(rows[i])))
            {
                rows.RemoveAt(i);
            }
        }

        var present = new HashSet<TKey>(rows.Select(rowKey), comparer);
        for (var i = 0; i < target.Count; i++)
        {
            var key = itemKey(target[i]);
            if (!present.Contains(key))
            {
                rows.Insert(i, create(target[i]));
                continue;
            }

            if (!comparer.Equals(rowKey(rows[i]), key))
            {
                var from = i + 1;
                while (!comparer.Equals(rowKey(rows[from]), key))
                {
                    from++;
                }

                rows.Move(from, i);
            }

            update(rows[i], target[i]);
        }
    }
}
