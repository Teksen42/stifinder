using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Stifinder.Core.Tidy;

/// <summary>
/// One line in a journal. A journal is one JSON object per line and is only ever added to, so a power cut can damage
/// the last line at most. "move" and "recycle" are written before the file is touched and "done" after.
/// </summary>
internal sealed record JournalLine(
    string Type,
    int? Number = null,
    string? From = null,
    string? To = null,
    long? Size = null,
    string? Folder = null,
    string? Root = null,
    DateTime? TimeUtc = null);

internal sealed class JournalEntry(JournalLine line)
{
    public int Number { get; } = line.Number ?? 0;

    public bool IsRecycle { get; } = line.Type == JournalFile.Recycle;

    public string From { get; } = line.From ?? "";

    public string To { get; } = line.To ?? "";

    public long Size { get; } = line.Size ?? -1;

    public bool Confirmed { get; set; }

    public bool Failed { get; set; }

    /// <summary>Put back, or given up because the file is gone.</summary>
    public bool Closed { get; set; }

    /// <summary>
    /// True when the file was moved. Without a confirmation the disk decides: the program can have stopped between the
    /// move and the line that says so.
    /// </summary>
    public bool Happened => !Failed && (Confirmed || (!File.Exists(From) && (IsRecycle || LiesAt(To))));

    /// <summary>True when the undo moved the file back but stopped before it was written down.</summary>
    public bool IsBackAlready => !File.Exists(To) && LiesAt(From);

    private bool LiesAt(string path) => new FileInfo(path) is { Exists: true } file && (Size < 0 || file.Length == Size);
}

internal sealed record JournalContent(string Id, string Root, DateTime TimeUtc, IReadOnlyList<JournalEntry> Entries, IReadOnlyList<string> Folders, bool Undone);

internal sealed partial class JournalFile : IDisposable
{
    public const string Start = "start";
    public const string Folder = "folder";
    public const string Move = "move";
    public const string Recycle = "recycle";
    public const string Done = "done";
    public const string Failed = "failed";
    public const string Closed = "closed";
    public const string Undone = "undone";

    private const string Extension = ".jsonl";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, // Only ever read as JSON, and æøå stay readable.
    };

    private readonly FileStream _stream;

    private JournalFile(string id, FileStream stream) => (Id, _stream) = (id, stream);

    public string Id { get; }

    public static JournalFile Create(string folder, string root, DateTime nowUtc)
    {
        Directory.CreateDirectory(folder);
        for (var number = 1; ; number++)
        {
            // The number keeps two tidy-ups in the same second apart, and in order.
            var id = string.Create(CultureInfo.InvariantCulture, $"{nowUtc:yyyyMMdd-HHmmss}-{number:000}");
            if (number < 999 && File.Exists(PathOf(folder, id)))
            {
                continue;
            }

            var journal = new JournalFile(id, new FileStream(PathOf(folder, id), FileMode.CreateNew, FileAccess.Write, FileShare.Read, bufferSize: 0));
            try
            {
                journal.Write(new JournalLine(Start, Root: root, TimeUtc: nowUtc), toDisk: true);
                return journal;
            }
            catch
            {
                journal.Dispose();
                throw;
            }
        }
    }

    public static JournalFile Append(string folder, string id)
    {
        var stream = new FileStream(PathOf(folder, id), FileMode.Open, FileAccess.ReadWrite, FileShare.Read, bufferSize: 0);
        if (stream.Length > 0)
        {
            // A line that was cut off must not swallow the next one.
            stream.Seek(-1, SeekOrigin.End);
            if (stream.ReadByte() != '\n')
            {
                stream.WriteByte((byte)'\n');
            }
        }

        return new JournalFile(id, stream);
    }

    /// <param name="line">What to add.</param>
    /// <param name="toDisk">Waits until the line is on the disk itself, so it survives a power cut.</param>
    public void Write(JournalLine line, bool toDisk = false)
    {
        var end = _stream.Position;
        try
        {
            _stream.Write(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(line, Json) + "\n"));
            _stream.Flush(toDisk);
        }
        catch (IOException)
        {
            _stream.SetLength(end); // Half a line, from a full disk, would spoil the next one.
            throw;
        }
    }

    /// <summary>For what the disk also shows. The file has been moved, so a journal that cannot be written is no failure.</summary>
    public void TryWrite(JournalLine line)
    {
        try
        {
            Write(line);
        }
        catch (IOException)
        {
            // The undo looks at the files themselves when a line is missing.
        }
    }

    public void Dispose() => _stream.Dispose();

    /// <summary>Null when there is no such journal, or its first line cannot be read. Other damaged lines are skipped.</summary>
    public static JournalContent? Read(string folder, string id)
    {
        if (!IdShape().IsMatch(id))
        {
            return null; // The id becomes part of a path.
        }

        JournalLine? start = null;
        var entries = new Dictionary<int, JournalEntry>();
        var folders = new List<string>();
        var undone = false;
        try
        {
            using var stream = new FileStream(PathOf(folder, id), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            while (reader.ReadLine() is { } text)
            {
                if (Parse(text) is not { } line)
                {
                    continue;
                }

                var entry = line.Number is { } number ? entries.GetValueOrDefault(number) : null;
                switch (line.Type)
                {
                    case Start:
                        start ??= line;
                        break;
                    case Folder when line.Folder is not null:
                        folders.Add(line.Folder);
                        break;
                    case Move or Recycle when line.Number is { } key && line.From is not null:
                        entries[key] = new JournalEntry(line);
                        break;
                    case Done when entry is not null:
                        entry.Confirmed = true;
                        break;
                    case Failed when entry is not null:
                        entry.Failed = true;
                        break;
                    case Closed when entry is not null:
                        entry.Closed = true;
                        break;
                    case Undone:
                        undone = true;
                        break;
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        return start is { Root.Length: > 0, TimeUtc: { } time }
            ? new JournalContent(id, start.Root, DateTime.SpecifyKind(time, DateTimeKind.Utc), [.. entries.Values.OrderBy(entry => entry.Number)], folders, undone)
            : null;
    }

    /// <summary>Newest first.</summary>
    public static IEnumerable<JournalContent> ReadAll(string folder)
    {
        string[] files;
        try
        {
            files = Directory.Exists(folder) ? Directory.GetFiles(folder, "*" + Extension) : [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            files = [];
        }

        return files
            .Select(file => Read(folder, Path.GetFileNameWithoutExtension(file)))
            .OfType<JournalContent>()
            .OrderByDescending(journal => journal.TimeUtc)
            .ThenByDescending(journal => journal.Id, StringComparer.Ordinal);
    }

    private static JournalLine? Parse(string text)
    {
        try
        {
            return JsonSerializer.Deserialize<JournalLine>(text, Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string PathOf(string folder, string id) => Path.Combine(folder, id + Extension);

    [GeneratedRegex(@"\A[0-9a-f-]{1,40}\z")]
    private static partial Regex IdShape();
}
