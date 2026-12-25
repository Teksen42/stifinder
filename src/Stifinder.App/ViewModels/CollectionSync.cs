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
        Dictionary<TKey, int>? places = null;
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
                if (comparer.Equals(rowKey(rows[i + 1]), key))
                {
                    // The row here has moved down. Sending it to its new place is one step; pulling every other row up is thousands.
                    places ??= Places(target, itemKey, comparer);
                    rows.Move(i, Math.Min(places[rowKey(rows[i])], rows.Count - 1));
                }
                else
                {
                    var from = i + 2;
                    while (!comparer.Equals(rowKey(rows[from]), key))
                    {
                        from++;
                    }

                    rows.Move(from, i);
                }
            }

            update(rows[i], target[i]);
        }
    }

    private static Dictionary<TKey, int> Places<TItem, TKey>(IReadOnlyList<TItem> target, Func<TItem, TKey> itemKey, IEqualityComparer<TKey> comparer)
        where TKey : notnull
    {
        var places = new Dictionary<TKey, int>(target.Count, comparer);
        for (var i = 0; i < target.Count; i++)
        {
            places[itemKey(target[i])] = i;
        }

        return places;
    }
}
