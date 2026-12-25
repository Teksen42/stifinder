using System.Buffers;

namespace Stifinder.Core.Text;

/// <summary>
/// Collects the words closest to one that may be misspelled. Give it every word there is, and only those with the fewest
/// letters wrong are kept. Two letters that have changed places are one mistake, as "kontarkt" for "kontrakt".
/// </summary>
/// <param name="word">Normalized.</param>
/// <param name="mistakes">The most letters that may be wrong.</param>
public sealed class CloseWords(string word, int mistakes)
{
    /// <summary>Shorter words are close to so many others that a guess is as often wrong as right.</summary>
    public const int ShortestWord = 5;

    private readonly HashSet<string> _found = new(StringComparer.Ordinal);

    /// <summary>In the order they were given.</summary>
    public IReadOnlyCollection<string> Found => _found;

    /// <summary>How many letters are wrong in the ones that were found.</summary>
    public int Mistakes { get; private set; } = int.MaxValue;

    /// <summary>True for a word where it makes sense to look for others. A number is not misspelled, it is another number.</summary>
    public static bool CanBeMisspelled(string word)
    {
        ArgumentNullException.ThrowIfNull(word);
        return word.Length >= ShortestWord && !word.Contains(' ', StringComparison.Ordinal) && !word.AsSpan().ContainsAnyInRange('0', '9');
    }

    /// <summary>How many letters may be wrong in a word of this length.</summary>
    public static int Allowed(string word)
    {
        ArgumentNullException.ThrowIfNull(word);
        return word.Length < 8 ? 1 : 2;
    }

    public void Try(ReadOnlySpan<char> candidate)
    {
        // Hardly anyone gets the first letter wrong, other than by forgetting it or writing the second one first.
        if (candidate.Length < ShortestWord - 1 || (candidate[0] != word[0] && candidate[0] != word[1]))
        {
            return;
        }

        var limit = Math.Min(mistakes, Mistakes);
        var distance = Distance(word, candidate, limit);
        if (distance > limit || distance == 0)
        {
            return;
        }

        if (distance < Mistakes)
        {
            _found.Clear();
            Mistakes = distance;
        }

        _found.Add(candidate.ToString());
    }

    /// <summary>
    /// Typing mistakes between two words: a letter missing, added, wrong, or two swapped.
    /// Returns <paramref name="limit"/> + 1 as soon as there are more than <paramref name="limit"/>.
    /// </summary>
    public static int Distance(ReadOnlySpan<char> left, ReadOnlySpan<char> right, int limit)
    {
        if (Math.Abs(left.Length - right.Length) > limit)
        {
            return limit + 1;
        }

        var width = right.Length + 1;
        var rented = ArrayPool<int>.Shared.Rent(width * 3);
        try
        {
            var before = rented.AsSpan(0, width);
            var previous = rented.AsSpan(width, width);
            var current = rented.AsSpan(width * 2, width);
            for (var j = 0; j < width; j++)
            {
                previous[j] = j;
            }

            for (var i = 1; i <= left.Length; i++)
            {
                current[0] = i;
                var best = i;
                for (var j = 1; j < width; j++)
                {
                    var cost = left[i - 1] == right[j - 1] ? 0 : 1;
                    var value = Math.Min(Math.Min(current[j - 1], previous[j]) + 1, previous[j - 1] + cost);
                    if (i > 1 && j > 1 && left[i - 1] == right[j - 2] && left[i - 2] == right[j - 1])
                    {
                        value = Math.Min(value, before[j - 2] + 1);
                    }

                    current[j] = value;
                    best = Math.Min(best, value);
                }

                if (best > limit)
                {
                    return limit + 1;
                }

                var oldest = before;
                before = previous;
                previous = current;
                current = oldest;
            }

            return Math.Min(previous[right.Length], limit + 1);
        }
        finally
        {
            ArrayPool<int>.Shared.Return(rented);
        }
    }
}
