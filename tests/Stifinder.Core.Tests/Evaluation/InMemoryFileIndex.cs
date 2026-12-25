using Stifinder.Core.Model;
using Stifinder.Core.Text;

namespace Stifinder.Core.Tests.Evaluation;

/// <summary>
/// An index held in memory, for measuring the search and for tests. It keeps the promises of
/// <see cref="IFileIndex"/>, with its own small full-text search (BM25) in place of SQLite's.
/// </summary>
public sealed class InMemoryFileIndex : IFileIndex
{
    private readonly Lock _gate = new();
    private readonly Dictionary<long, string> _texts;
    private readonly Dictionary<string, FileEntry> _byPath;
    private readonly Dictionary<string, List<Posting>> _words = new(StringComparer.Ordinal);
    private readonly Dictionary<long, int> _lengths = [];
    private readonly string[] _sortedWords;
    private readonly double _averageLength;
    private IReadOnlyList<FileEntry> _entries;
    private int _version = 1;

    public InMemoryFileIndex(IReadOnlyList<FileEntry> entries, IReadOnlyDictionary<long, string>? texts = null)
    {
        ArgumentNullException.ThrowIfNull(entries);
        _entries = entries;
        _byPath = entries.ToDictionary(entry => entry.Path, StringComparer.OrdinalIgnoreCase);
        _texts = texts is null ? [] : new(texts);
        foreach (var (id, text) in _texts)
        {
            var words = TextNormalizer.Words(text);
            _lengths[id] = words.Count;
            for (var i = 0; i < words.Count; i++)
            {
                if (!_words.TryGetValue(words[i], out var postings))
                {
                    _words[words[i]] = postings = [];
                }

                postings.Add(new Posting(id, i));
            }
        }

        _sortedWords = [.. _words.Keys.Order(StringComparer.Ordinal)];
        _averageLength = _lengths.Count == 0 ? 1 : Math.Max(1, _lengths.Values.Average());
    }

    private readonly record struct Posting(long Id, int Position);

    public event EventHandler? Changed;

    public int Version => _version;

    public IndexProgress Progress => new(_entries.Count, _texts.Count, _texts.Count, false, DateTime.UnixEpoch);

    public IReadOnlyList<FileEntry> Snapshot() => _entries;

    public string? GetText(long fileId) => _texts.GetValueOrDefault(fileId);

    public FileEntry? Find(string path) => _byPath.GetValueOrDefault(path);

    /// <summary>Swaps the list of files, as the real index does when something changes on the disk.</summary>
    public void Replace(IReadOnlyList<FileEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        lock (_gate)
        {
            _entries = entries;
            _byPath.Clear();
            foreach (var entry in entries)
            {
                _byPath[entry.Path] = entry;
            }

            _version++;
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    public IReadOnlyDictionary<long, double> SearchContent(IReadOnlyCollection<string> normalizedTerms, int limit = 2000)
    {
        ArgumentNullException.ThrowIfNull(normalizedTerms);
        var scores = new Dictionary<long, double>();
        foreach (var term in normalizedTerms)
        {
            var words = term.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0)
            {
                continue;
            }

            var hits = Matching(words[0], prefix: words.Length == 1 && term.Length >= 4);
            for (var i = 1; i < words.Length; i++)
            {
                var offset = i;
                var following = Matching(words[i], prefix: i == words.Length - 1 && term.Length >= 4).ToHashSet();
                hits = hits.Where(hit => following.Contains(new Posting(hit.Id, hit.Position + offset)));
            }

            var counts = hits.GroupBy(hit => hit.Id).ToDictionary(group => group.Key, group => group.Count());
            var rarity = Math.Log(1 + ((_texts.Count - counts.Count + 0.5) / (counts.Count + 0.5)));
            foreach (var (id, count) in counts)
            {
                var length = 0.25 + (0.75 * _lengths[id] / _averageLength);
                scores[id] = scores.GetValueOrDefault(id) + (rarity * count * 2.2 / (count + (1.2 * length)));
            }
        }

        if (scores.Count == 0)
        {
            return scores;
        }

        var best = scores.Values.Max();
        var worst = scores.Values.Min();
        return scores
            .OrderByDescending(score => score.Value)
            .Take(limit)
            .ToDictionary(score => score.Key, score => best > worst ? (score.Value - worst) / (best - worst) : 1);
    }

    public bool HasWord(string normalizedWord) => _words.ContainsKey(normalizedWord);

    public IReadOnlyCollection<string> SimilarWords(string normalizedWord, int mistakes)
    {
        ArgumentNullException.ThrowIfNull(normalizedWord);
        if (!CloseWords.CanBeMisspelled(normalizedWord))
        {
            return [];
        }

        var close = new CloseWords(normalizedWord, mistakes);
        foreach (var word in _sortedWords)
        {
            close.Try(word);
        }

        return close.Found;
    }

    private IEnumerable<Posting> Matching(string word, bool prefix)
    {
        if (!prefix)
        {
            return _words.GetValueOrDefault(word, []);
        }

        var at = Array.BinarySearch(_sortedWords, word, StringComparer.Ordinal);
        return _sortedWords
            .Skip(at < 0 ? ~at : at)
            .TakeWhile(candidate => candidate.StartsWith(word, StringComparison.Ordinal))
            .SelectMany(candidate => _words[candidate]);
    }
}
