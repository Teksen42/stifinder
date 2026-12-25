using Stifinder.Core.Model;
using Stifinder.Core.Text;

namespace Stifinder.Safety.Tests.Support;

/// <summary>An index in memory, so what the search does with it can be tested without files.</summary>
public sealed class MadeUpIndex : IFileIndex
{
    private readonly List<FileEntry> _files = [];
    private readonly Dictionary<long, string> _texts = [];

    public int Version => _files.Count;

    public IndexProgress Progress => new(_files.Count, _texts.Count, _texts.Count, false, DateTime.UtcNow);

    public event EventHandler? Changed
    {
        add { }
        remove { }
    }

    public MadeUpIndex With(string path, string text)
    {
        var id = _files.Count + 1;
        var extension = Path.GetExtension(path).TrimStart('.').ToLowerInvariant();
        var changed = new DateTime(2026, 11, 3, 9, 0, 0, DateTimeKind.Utc).AddDays(-id);
        _files.Add(new FileEntry(id, path, Path.GetFileName(path), Path.GetDirectoryName(path)!, extension, FileKinds.FromExtension(extension), 1000 + id, changed, changed, ContentState.Indexed));
        _texts[id] = text;
        return this;
    }

    public IReadOnlyList<FileEntry> Snapshot() => _files;

    public IReadOnlyDictionary<long, double> SearchContent(IReadOnlyCollection<string> normalizedTerms, int limit = 2000)
    {
        var result = new Dictionary<long, double>();
        foreach (var (id, text) in _texts)
        {
            var words = TextNormalizer.Words(text);
            var hits = normalizedTerms.Count(term => words.Any(word => word == term || (term.Length >= 4 && word.StartsWith(term, StringComparison.Ordinal))));
            if (hits > 0)
            {
                result[id] = (double)hits / normalizedTerms.Count;
            }
        }

        return result;
    }

    public string? GetText(long fileId) => _texts.GetValueOrDefault(fileId);

    public FileEntry? Find(string path) => _files.Find(file => string.Equals(file.Path, path, StringComparison.OrdinalIgnoreCase));
}
