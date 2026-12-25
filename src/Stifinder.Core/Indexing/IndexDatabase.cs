using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using Stifinder.Core.Model;
using Stifinder.Core.Text;

namespace Stifinder.Core.Indexing;

/// <summary>Where a file stands with text recognition.</summary>
internal enum Recognition
{
    /// <summary>Has text of its own, or is of a kind without pictures.</summary>
    None,

    /// <summary>A picture or a scanned PDF nobody has read yet.</summary>
    Wanted,
    Done,
}

/// <summary>One row about a file.</summary>
/// <param name="RetryWhenSeen">The file was locked or vanished. That says nothing about the file, so it is tried again at the next scan.</param>
/// <param name="Crashes">How many times the program has stopped in the middle of reading this file.</param>
internal sealed record StoredFile(
    long Id,
    string Path,
    bool IsFolder,
    long Size,
    DateTime ModifiedUtc,
    DateTime CreatedUtc,
    ContentState State,
    Recognition Recognition,
    bool RetryWhenSeen,
    int Crashes);

/// <summary>A text made ready for the database: packed for showing, normalized for searching. Made on the reading threads, because it takes time.</summary>
internal sealed partial class StoredText
{
    private StoredText(byte[] packed, string normalized)
    {
        Packed = packed;
        Normalized = normalized;
    }

    public byte[] Packed { get; }

    public string Normalized { get; }

    /// <summary>Null when there is no text. Only takes <see cref="MaskedText"/>, so nothing unmasked can get here.</summary>
    public static StoredText? From(MaskedText text) => text.HasContent ? new StoredText(Pack(text.Value), TextNormalizer.Normalize(WithWholeWords(text.Value))) : null;

    public static string Unpack(byte[] packed)
    {
        using var stream = new BrotliStream(new MemoryStream(packed), CompressionMode.Decompress);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    /// <summary>
    /// Adds the words that are divided at the end of a line once more in one piece. Only for searching: we cannot
    /// know whether the hyphen belongs there, so the text itself is left alone.
    /// </summary>
    private static string WithWholeWords(string text)
    {
        var whole = new StringBuilder();
        foreach (Match word in DividedWord().Matches(text))
        {
            whole.Append('\n').Append(word.Groups["start"].ValueSpan).Append(word.Groups["end"].ValueSpan);
        }

        return whole.Length == 0 ? text : text + whole;
    }

    [GeneratedRegex(@"(?<start>\p{L}{2,40})[-\u2010\u00AD]\n(?<end>\p{Ll}{2,40})", RegexOptions.ExplicitCapture)]
    private static partial Regex DividedWord();

    private static byte[] Pack(string text)
    {
        const int Quality = 4;
        const int Window = 20;
        var plain = Encoding.UTF8.GetBytes(text);
        var packed = new byte[BrotliEncoder.GetMaxCompressedLength(plain.Length)];
        return BrotliEncoder.TryCompress(plain, packed, out var length, Quality, Window)
            ? packed[..length]
            : throw new InvalidOperationException("Brotli could not pack the text.");
    }
}

/// <summary>
/// The saved index: one table of files, their texts, and a full-text table. One thread writes through
/// <see cref="Write"/>; searching is safe from any thread at the same time.
/// </summary>
internal sealed class IndexDatabase : IDisposable
{
    /// <summary>Raise this when the tables change, or when files should be read again because the reading or the masking of personal numbers has become better.</summary>
    private const int SchemaVersion = 1;

    private const string LastFullScanKey = "last_full_scan";
    private const string LeftoversKey = "leftover_words";

    private const string Schema = """
        CREATE TABLE files (
            id INTEGER PRIMARY KEY,
            path TEXT NOT NULL,
            is_folder INTEGER NOT NULL,
            size INTEGER NOT NULL,
            modified INTEGER NOT NULL,
            created INTEGER NOT NULL,
            state INTEGER NOT NULL,
            recognition INTEGER NOT NULL,
            retry INTEGER NOT NULL,
            crashes INTEGER NOT NULL
        );
        CREATE TABLE texts (id INTEGER PRIMARY KEY, packed BLOB NOT NULL);
        CREATE TABLE facts (name TEXT PRIMARY KEY, value TEXT NOT NULL) WITHOUT ROWID;
        CREATE VIRTUAL TABLE words USING fts5(body, content='', contentless_delete=1, tokenize="unicode61 remove_diacritics 0");
        """;

    private readonly string _path;
    private readonly SqliteConnection _writer;
    private readonly ConcurrentBag<SqliteConnection> _readers = [];
    private readonly ReaderWriterLockSlim _closing = new();
    private readonly SqliteCommand _saveFile;
    private readonly SqliteCommand _removeFile;
    private readonly SqliteCommand _saveText;
    private readonly SqliteCommand _removeText;
    private readonly SqliteCommand _saveWords;
    private readonly SqliteCommand _removeWords;
    private bool _isClosed;
    private bool _removedWords;
    private volatile bool _hasLeftovers;

    private IndexDatabase(string path, SqliteConnection writer, bool startedOver)
    {
        _path = path;
        _writer = writer;
        StartedOver = startedOver;
        _saveFile = Prepare(
            "INSERT OR REPLACE INTO files VALUES ($id, $path, $folder, $size, $modified, $created, $state, $recognition, $retry, $crashes)",
            "$id", "$path", "$folder", "$size", "$modified", "$created", "$state", "$recognition", "$retry", "$crashes");
        _removeFile = Prepare("DELETE FROM files WHERE id = $id", "$id");
        _saveText = Prepare("INSERT OR REPLACE INTO texts VALUES ($id, $packed)", "$id", "$packed");
        _removeText = Prepare("DELETE FROM texts WHERE id = $id", "$id");
        _saveWords = Prepare("INSERT INTO words (rowid, body) VALUES ($id, $body)", "$id", "$body");
        _removeWords = Prepare("DELETE FROM words WHERE rowid = $id", "$id");
        _hasLeftovers = Fact(LeftoversKey) == "1";
    }

    /// <summary>True when there was no usable index, so everything has to be read again.</summary>
    public bool StartedOver { get; }

    /// <summary>
    /// True when words of removed or changed texts still lie in the full-text table. It only marks them as gone, and
    /// they stay in the file until <see cref="ScrubWords"/> has run. Remembered in the file, so it survives a restart.
    /// </summary>
    public bool HasLeftoverWords => _hasLeftovers;

    public DateTime? LastFullScanUtc
    {
        get => Fact(LastFullScanKey) is { } text && long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)
            ? new DateTime(ticks, DateTimeKind.Utc)
            : null;
        set => SetFact(LastFullScanKey, (value ?? DateTime.UnixEpoch).Ticks.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// Opens the index. A damaged one, or one from another version of the program, is thrown away and made again. It is not
    /// kept, because it has the text of the user's files.
    /// </summary>
    public static IndexDatabase Open(string path)
    {
        var existed = File.Exists(path);
        try
        {
            if (TryOpen(path) is { } writer)
            {
                return new IndexDatabase(path, writer, startedOver: !existed);
            }
        }
        catch (SqliteException e) when (IsDamage(e))
        {
        }

        Delete(path);
        return new IndexDatabase(path, TryOpen(path)!, startedOver: true);
    }

    /// <summary>True when the file itself is broken, and not just busy or full.</summary>
    public static bool IsDamage(SqliteException e) => e.SqliteErrorCode is 11 or 26; // CORRUPT, NOTADB

    public static void Delete(string path)
    {
        File.Delete(path + "-wal");
        File.Delete(path + "-shm");
        File.Delete(path);
    }

    public List<StoredFile> Load()
    {
        var files = new List<StoredFile>();
        using var command = _writer.CreateCommand();
        command.CommandText = "SELECT id, path, is_folder, size, modified, created, state, recognition, retry, crashes FROM files ORDER BY id";
        using var row = command.ExecuteReader();
        while (row.Read())
        {
            files.Add(new StoredFile(
                row.GetInt64(0),
                row.GetString(1),
                row.GetInt64(2) != 0,
                row.GetInt64(3),
                new DateTime(row.GetInt64(4), DateTimeKind.Utc),
                new DateTime(row.GetInt64(5), DateTimeKind.Utc),
                (ContentState)row.GetInt32(6),
                (Recognition)row.GetInt32(7),
                row.GetInt64(8) != 0,
                row.GetInt32(9)));
        }

        return files;
    }

    /// <summary>Runs the changes as one transaction. All of them happen, or none.</summary>
    public void Write(Action changes)
    {
        using var transaction = _writer.BeginTransaction();
        foreach (var command in (SqliteCommand[])[_saveFile, _removeFile, _saveText, _removeText, _saveWords, _removeWords])
        {
            command.Transaction = transaction;
        }

        changes();
        if (_removedWords && !_hasLeftovers)
        {
            SetFact(LeftoversKey, "1", transaction);
        }

        transaction.Commit();
        _hasLeftovers |= _removedWords;
        _removedWords = false;
    }

    /// <summary>
    /// Writes the full-text table anew without the words of removed texts, and empties the log of changes, where old
    /// pages can lie. Takes as long as the index is large, so it is for when nothing else is waiting. Call it from the
    /// writing thread, outside <see cref="Write"/>.
    /// </summary>
    public void ScrubWords()
    {
        using (var transaction = _writer.BeginTransaction())
        {
            using var optimize = _writer.CreateCommand();
            optimize.Transaction = transaction;
            optimize.CommandText = "INSERT INTO words(words) VALUES('optimize')";
            optimize.ExecuteNonQuery();
            SetFact(LeftoversKey, "0", transaction);
            transaction.Commit();
        }

        _hasLeftovers = false;
        GiveBackRoom();
        Execute(_writer, "PRAGMA wal_checkpoint(TRUNCATE);");
    }

    /// <summary>
    /// SQLite keeps the room of what is removed for later. When that is most of the file, for example because a whole
    /// drive is no longer searched, the file is written anew without it. The new one is made in memory, so not a huge one.
    /// </summary>
    private void GiveBackRoom()
    {
        const long LeastPages = 1000;
        const long MostToCopy = 512L * 1024 * 1024;
        var empty = Scalar(_writer, "PRAGMA freelist_count");
        var used = Scalar(_writer, "PRAGMA page_count") - empty;
        if (empty >= LeastPages && empty > used && used * Scalar(_writer, "PRAGMA page_size") <= MostToCopy)
        {
            Execute(_writer, "VACUUM;");
        }
    }

    public void SaveFile(StoredFile file) => Run(_saveFile,
        file.Id, file.Path, file.IsFolder ? 1 : 0, file.Size, file.ModifiedUtc.Ticks, file.CreatedUtc.Ticks,
        (int)file.State, (int)file.Recognition, file.RetryWhenSeen ? 1 : 0, file.Crashes);

    /// <summary>Replaces the text of a file, in both tables. Null removes it.</summary>
    public void SaveText(long id, StoredText? text)
    {
        _removedWords |= Run(_removeWords, id) > 0;
        if (text is null)
        {
            Run(_removeText, id);
            return;
        }

        Run(_saveText, id, text.Packed);
        Run(_saveWords, id, text.Normalized);
    }

    public void Remove(long id)
    {
        SaveText(id, null);
        Run(_removeFile, id);
    }

    public string? GetText(long id) => Read(null, connection =>
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT packed FROM texts WHERE id = $id";
        command.Parameters.AddWithValue("$id", id);
        return command.ExecuteScalar() is byte[] packed ? StoredText.Unpack(packed) : null;
    });

    /// <summary>File id to score for the files where any of the terms is found. The best has 1.</summary>
    public IReadOnlyDictionary<long, double> Search(IReadOnlyCollection<string> terms, int limit)
    {
        var scores = new Dictionary<long, double>();
        var question = FullTextQuestion.From(terms);
        if (question.Length == 0 || limit <= 0)
        {
            return scores;
        }

        return Read(scores, connection =>
        {
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT rowid, rank FROM words WHERE words MATCH $question ORDER BY rank LIMIT $limit";
            command.Parameters.AddWithValue("$question", question);
            command.Parameters.AddWithValue("$limit", limit);
            using var row = command.ExecuteReader();
            var best = 0.0;
            while (row.Read())
            {
                // SQLite gives the best hit the lowest number, below zero.
                var score = -row.GetDouble(1);
                best = scores.Count == 0 ? score : best;
                scores[row.GetInt64(0)] = best > 0 ? Math.Clamp(score / best, 0, 1) : 1;
            }

            return scores;
        });
    }

    public bool HasWord(string word) => word.Any(char.IsLetterOrDigit) && Read(false, connection =>
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT EXISTS (SELECT 1 FROM words WHERE words MATCH $word)";
        command.Parameters.AddWithValue("$word", $"\"{word.Replace("\"", "\"\"", StringComparison.Ordinal)}\"");
        return command.ExecuteScalar() is 1L;
    });

    /// <summary>
    /// The words closest to a misspelled one, from the full-text table's own list of them. It is the same masked text that
    /// can be searched, and nothing more is stored. Mistakes are mostly late in a word, so those that begin the same are
    /// tried first, in case the time runs out.
    /// </summary>
    public IReadOnlyCollection<string> SimilarWords(string word, int mistakes, TimeSpan within)
    {
        if (!CloseWords.CanBeMisspelled(word) || mistakes <= 0)
        {
            return [];
        }

        var close = new CloseWords(word, mistakes);
        return Read(close.Found, connection =>
        {
            var watch = Stopwatch.StartNew();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT term FROM temp.vocabulary WHERE term >= $from AND term < $to";
            var from = command.Parameters.Add("$from", SqliteType.Text);
            var to = command.Parameters.Add("$to", SqliteType.Text);
            var (one, two, three) = (word[..1], word[..2], word[..3]);
            (string, string)[] places =
            [
                (three, After(three)),
                (two, three), (After(three), After(two)),
                (one, two), (After(two), After(one)),
                (word[1..2], After(word[1..2])),
            ];
            foreach (var (first, last) in places)
            {
                (from.Value, to.Value) = (first, last);
                using var row = command.ExecuteReader();
                while (row.Read())
                {
                    if (watch.Elapsed > within)
                    {
                        return close.Found;
                    }

                    close.Try(row.GetString(0));
                }
            }

            return close.Found;
        });

        static string After(string text) => text[..^1] + (char)(text[^1] + 1);
    }

    public void Dispose()
    {
        _closing.EnterWriteLock();
        try
        {
            if (_isClosed)
            {
                return;
            }

            _isClosed = true;
            while (_readers.TryTake(out var reader))
            {
                reader.Dispose();
            }

            foreach (var command in (SqliteCommand[])[_saveFile, _removeFile, _saveText, _removeText, _saveWords, _removeWords])
            {
                command.Dispose();
            }

            _writer.Dispose();
        }
        finally
        {
            _closing.ExitWriteLock();
        }
    }

    /// <summary>Null when the file belongs to another version of the program.</summary>
    private static SqliteConnection? TryOpen(string path)
    {
        var connection = Connect(path);
        try
        {
            // secure_delete: what is removed is written over with zeroes, and not just marked as free, so the text of a
            // deleted file cannot be read out of the database file afterwards.
            Execute(connection, "PRAGMA journal_mode = WAL; PRAGMA synchronous = NORMAL; PRAGMA temp_store = MEMORY; PRAGMA journal_size_limit = 33554432; PRAGMA cache_size = -16000; PRAGMA secure_delete = ON;");
            var version = Scalar(connection, "PRAGMA user_version");
            var isEmpty = Scalar(connection, "SELECT count(*) FROM sqlite_master") == 0;
            if (isEmpty)
            {
                using var transaction = connection.BeginTransaction();
                Execute(connection, Schema + $"PRAGMA user_version = {SchemaVersion};");
                transaction.Commit();
            }
            else if (version != SchemaVersion)
            {
                connection.Dispose();
                return null;
            }

            // Reads the first pages of every table, so damage there shows now and not in the middle of a search.
            Scalar(connection, "SELECT (SELECT count(*) FROM files) + (SELECT count(*) FROM (SELECT 1 FROM texts LIMIT 1)) + (SELECT count(*) FROM words WHERE words MATCH 'x')");
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    private static SqliteConnection Connect(string path)
    {
        // No pool: it would keep the file open after we have closed it.
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false, DefaultTimeout = 10 }.ToString());
        try
        {
            connection.Open();
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    private T Read<T>(T whenClosed, Func<SqliteConnection, T> read)
    {
        _closing.EnterReadLock();
        try
        {
            if (_isClosed)
            {
                return whenClosed;
            }

            if (!_readers.TryTake(out var connection))
            {
                connection = Connect(_path);
                Execute(connection, "PRAGMA temp_store = MEMORY; CREATE VIRTUAL TABLE temp.vocabulary USING fts5vocab(main, words, row); PRAGMA query_only = 1; PRAGMA cache_size = -8000;");
            }

            try
            {
                return read(connection);
            }
            finally
            {
                _readers.Add(connection);
            }
        }
        finally
        {
            _closing.ExitReadLock();
        }
    }

    private SqliteCommand Prepare(string sql, params string[] parameters)
    {
        var command = _writer.CreateCommand();
        command.CommandText = sql;
        foreach (var name in parameters)
        {
            command.Parameters.Add(new SqliteParameter { ParameterName = name });
        }

        return command;
    }

    private static int Run(SqliteCommand command, params ReadOnlySpan<object> values)
    {
        for (var i = 0; i < values.Length; i++)
        {
            command.Parameters[i].Value = values[i];
        }

        return command.ExecuteNonQuery();
    }

    private string? Fact(string name)
    {
        using var command = _writer.CreateCommand();
        command.CommandText = "SELECT value FROM facts WHERE name = $name";
        command.Parameters.AddWithValue("$name", name);
        return command.ExecuteScalar() as string;
    }

    private void SetFact(string name, string value, SqliteTransaction? transaction = null)
    {
        using var command = _writer.CreateCommand();
        command.Transaction = transaction ?? _saveFile.Transaction;
        command.CommandText = "INSERT OR REPLACE INTO facts VALUES ($name, $value)";
        command.Parameters.AddWithValue("$name", name);
        command.Parameters.AddWithValue("$value", value);
        command.ExecuteNonQuery();
    }

    private static void Execute(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static long Scalar(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }
}
