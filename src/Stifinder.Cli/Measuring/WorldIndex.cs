using System.Globalization;
using Microsoft.Data.Sqlite;
using Stifinder.Core.Model;
using Stifinder.Core.Text;

namespace Stifinder.Cli.Measuring;

/// <summary>
/// One made-up person's files as an index in memory, with nothing on disk. The text goes through SQLite's full-text
/// search, as in the real index, so words are found and weighed the same way.
/// </summary>
internal sealed class WorldIndex : IFileIndex, IDisposable
{
    private readonly SqliteConnection _database = new("Data Source=:memory:");
    private readonly Lock _gate = new();
    private readonly List<FileEntry> _entries = [];
    private readonly Dictionary<long, EvalFile> _files = [];
    private readonly SortedSet<string> _words = new(StringComparer.Ordinal);
    private readonly Dictionary<string, FileEntry> _byPath = new(StringComparer.OrdinalIgnoreCase);

    public WorldIndex(IReadOnlyCollection<EvalFile> files)
    {
        _database.Open();
        Execute("CREATE VIRTUAL TABLE indhold USING fts5(tekst, tokenize = 'unicode61')");
        using (var transaction = _database.BeginTransaction())
        {
            foreach (var file in files)
            {
                Add(file);
            }

            transaction.Commit();
        }

        AddFolders();
        var read = _entries.Count(entry => entry.Content == ContentState.Indexed);
        Progress = new(_entries.Count, read, read, false, MeasureClock.Today.UtcDateTime);
    }

    public int Version => 1;

    public IndexProgress Progress { get; }

    /// <summary>Never raised: a world does not change.</summary>
    public event EventHandler? Changed
    {
        add { }
        remove { }
    }

    public IReadOnlyList<FileEntry> Snapshot() => _entries;

    /// <summary>The id the file or folder has in the set, or null for a folder the set does not mention.</summary>
    public string? IdOf(FileEntry entry) => _files.GetValueOrDefault(entry.Id)?.Id;

    public string? GetText(long fileId) => _files.GetValueOrDefault(fileId)?.Text;

    public FileEntry? Find(string path) => _byPath.GetValueOrDefault(path);

    public IReadOnlyDictionary<long, double> SearchContent(IReadOnlyCollection<string> normalizedTerms, int limit = 2000)
    {
        var terms = normalizedTerms.Where(term => term.Any(char.IsLetterOrDigit)).Select(Quote).ToList();
        if (terms.Count == 0)
        {
            return new Dictionary<long, double>();
        }

        var ranks = new List<(long Id, double Rank)>();
        lock (_gate)
        {
            using var command = _database.CreateCommand();
            command.CommandText = "SELECT rowid, bm25(indhold) FROM indhold WHERE indhold MATCH $terms ORDER BY bm25(indhold), rowid LIMIT $limit";
            command.Parameters.AddWithValue("$terms", string.Join(" OR ", terms));
            command.Parameters.AddWithValue("$limit", limit);
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                ranks.Add((reader.GetInt64(0), reader.GetDouble(1)));
            }
        }

        if (ranks.Count == 0)
        {
            return new Dictionary<long, double>();
        }

        // bm25 is lowest for the best hit. The contract wants 1 for the best and 0 for the worst.
        var (best, worst) = (ranks[0].Rank, ranks[^1].Rank);
        return ranks.ToDictionary(rank => rank.Id, rank => best == worst ? 1 : (worst - rank.Rank) / (worst - best));
    }

    public bool HasWord(string normalizedWord) => _words.Contains(normalizedWord);

    public IReadOnlyCollection<string> SimilarWords(string normalizedWord, int mistakes)
    {
        if (!CloseWords.CanBeMisspelled(normalizedWord))
        {
            return [];
        }

        var close = new CloseWords(normalizedWord, mistakes);
        foreach (var word in _words)
        {
            close.Try(word);
        }

        return close.Found;
    }

    public void Dispose() => _database.Dispose();

    private static string Quote(string term) =>
        $"\"{term.Replace("\"", "\"\"", StringComparison.Ordinal)}\"{(term.Length >= 4 ? " *" : "")}";

    private void Add(EvalFile file)
    {
        var hasText = !string.IsNullOrWhiteSpace(file.Text);
        var isFolder = file.Kind == FileKind.Folder;
        var extension = isFolder ? "" : Path.GetExtension(file.Path).TrimStart('.').ToLowerInvariant();
        var modified = MeasureClock.ParseUtc(file.Modified) ?? MeasureClock.Today.UtcDateTime;
        var entry = new FileEntry(
            _entries.Count + 1,
            file.Path,
            Path.GetFileName(file.Path),
            Path.GetDirectoryName(file.Path) ?? "",
            extension,
            file.Kind ?? FileKinds.FromExtension(extension),
            file.Size,
            modified,
            MeasureClock.ParseUtc(file.Created) ?? modified,
            hasText ? ContentState.Indexed : ContentState.NotApplicable);
        _entries.Add(entry);
        _files.Add(entry.Id, file);
        _byPath[entry.Path] = entry;

        if (hasText)
        {
            Execute("INSERT INTO indhold(rowid, tekst) VALUES ($id, $text)", ("$id", entry.Id), ("$text", TextNormalizer.Normalize(file.Text!)));
            _words.UnionWith(TextNormalizer.Words(file.Text!));
        }
    }

    /// <summary>
    /// The real index has the folders too, and they can take a place in the list. A set may leave some of them out,
    /// so the missing ones below the folder everything shares are added.
    /// </summary>
    private void AddFolders()
    {
        var inFolder = new Dictionary<string, List<FileEntry>>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in _entries)
        {
            for (var folder = file.Directory; !string.IsNullOrEmpty(folder); folder = Path.GetDirectoryName(folder))
            {
                if (!inFolder.TryGetValue(folder, out var files))
                {
                    inFolder[folder] = files = [];
                }

                files.Add(file);
            }
        }

        var all = _entries.Count;
        foreach (var (path, files) in inFolder.Where(folder => folder.Value.Count < all && !_byPath.ContainsKey(folder.Key)).OrderBy(folder => folder.Key, StringComparer.Ordinal))
        {
            var entry = new FileEntry(
                _entries.Count + 1,
                path,
                Path.GetFileName(path),
                Path.GetDirectoryName(path) ?? "",
                "",
                FileKind.Folder,
                0,
                files.Max(file => file.ModifiedUtc),
                files.Min(file => file.CreatedUtc),
                ContentState.NotApplicable);
            _entries.Add(entry);
            _byPath[path] = entry;
        }
    }

    private void Execute(string sql, params (string Name, object Value)[] parameters)
    {
        using var command = _database.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        command.ExecuteNonQuery();
    }
}

/// <summary>The day the questions are asked: 25 December 2026 at 12 in Denmark.</summary>
internal sealed class MeasureClock : TimeProvider
{
    private static readonly TimeZoneInfo Denmark = TimeZoneInfo.FindSystemTimeZoneById("Europe/Copenhagen");

    public static DateTimeOffset Today { get; } = new(2026, 12, 25, 12, 0, 0, TimeSpan.FromHours(1));

    public override TimeZoneInfo LocalTimeZone => Denmark;

    public override DateTimeOffset GetUtcNow() => Today.ToUniversalTime();

    /// <summary>Reads a time from the set. Without a zone it is Danish time.</summary>
    public static DateTime? ParseUtc(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        if (!DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var time))
        {
            throw new CliException($"\"{text}\" er ikke en dato. Skriv den som 2026-12-25T12:00:00.");
        }

        return time.Kind == DateTimeKind.Unspecified ? TimeZoneInfo.ConvertTimeToUtc(time, Denmark) : time.ToUniversalTime();
    }
}
