using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Stifinder.Core.Tidy;

/// <summary>
/// One line in a journal. A journal is one JSON object per line and is only ever added to, so a power cut can damage
/// the last line at most. "move" and "recycle" are written before the file is touched and "done" after. Size and times
/// are those of the file before it was touched. Moving it changes none of them.
/// </summary>
internal sealed record JournalLine(
    string Type,
    int? Number = null,
    string? From = null,
    string? To = null,
    long? Size = null,
    string? Folder = null,
    string? Root = null,
    DateTime? TimeUtc = null,
    DateTime? ModifiedUtc = null,
    DateTime? CreatedUtc = null);

internal enum Fate
{
    Moved,
    NotMoved,

    /// <summary>The program stopped in the middle, and what is on the disk does not tell what happened.</summary>
    Unknown,
}

internal sealed class JournalEntry(JournalLine line)
{
    public int Number { get; } = line.Number ?? 0;

    public bool IsRecycle { get; } = line.Type == JournalFile.Recycle;

    public string From { get; } = line.From ?? "";

    public string To { get; } = line.To ?? "";

    public bool Confirmed { get; set; }

    public bool Failed { get; set; }

    /// <summary>Put back.</summary>
    public bool Closed { get; set; }

    /// <summary>Where the undo was about to put the file, when its old name was taken.</summary>
    public string? Back { get; set; }

    /// <summary>
    /// What happened to the file. Without a confirmation the disk decides: the program can have stopped between the move
    /// and the line that says so. Then the file can also have been changed, or another one can have got its name.
    /// </summary>
    public Fate Fate
    {
        get
        {
            if (Failed || Confirmed)
            {
                return Failed ? Fate.NotMoved : Fate.Moved;
            }

            var (here, there) = (Look(From), IsRecycle ? Match.Missing : Look(To));
            return (here, there) switch
            {
                (_, Match.Same) => Fate.Moved,
                (Match.Same, _) => Fate.NotMoved,
                (_, Match.Changed) => Fate.Moved,
                (Match.Changed, Match.Missing) => Fate.NotMoved,
                _ => Fate.Unknown,
            };
        }
    }

    /// <summary>True when the file lies in the folder again: the undo stopped before it wrote so, or the user has moved it.</summary>
    public bool IsBackAlready => !File.Exists(To) && (Look(From) == Match.Same || (Back is not null && Look(Back) == Match.Same));

    private enum Match
    {
        Missing,

        /// <summary>Another file with the name.</summary>
        Other,

        /// <summary>Made at the same moment, so it is the same file with new content.</summary>
        Changed,
        Same,
    }

    private Match Look(string path)
    {
        var file = new FileInfo(path);
        return !file.Exists ? Match.Missing
            : (line.Size ?? file.Length) == file.Length && (line.ModifiedUtc ?? file.LastWriteTimeUtc) == file.LastWriteTimeUtc ? Match.Same
            : line.CreatedUtc == file.CreationTimeUtc ? Match.Changed
            : Match.Other;
    }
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
    public const string Back = "back";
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

    public static FileStream Open(string path, FileMode mode, FileAccess access) => new(path, mode, access, FileShare.Read, bufferSize: 0);

    public static JournalFile Create(string folder, string root, DateTime nowUtc, Func<string, FileMode, FileAccess, FileStream> open)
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

            var journal = new JournalFile(id, open(PathOf(folder, id), FileMode.CreateNew, FileAccess.Write));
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

    public static JournalFile Append(string folder, string id, Func<string, FileMode, FileAccess, FileStream> open)
    {
        var stream = open(PathOf(folder, id), FileMode.Open, FileAccess.ReadWrite);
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

    /// <summary>
    /// The lines from <see cref="TryWrite"/> are not waited for, because the next line that is takes them along. This is
    /// for the last one.
    /// </summary>
    public void TryFlush()
    {
        try
        {
            _stream.Flush(flushToDisk: true);
        }
        catch (IOException)
        {
            // As above.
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
                    case Move or Recycle when line.Number is { } key && IsWholePath(line.From) && (line.Type == Recycle || IsWholePath(line.To)):
                        entries[key] = new JournalEntry(line);
                        break;
                    case Done when entry is not null:
                        entry.Confirmed = true;
                        break;
                    case Failed when entry is not null:
                        entry.Failed = true;
                        break;
                    case Back when entry is not null && IsWholePath(line.To):
                        entry.Back = line.To;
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

        return start is { TimeUtc: { } time } && IsWholePath(start.Root)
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

    /// <summary>
    /// The journal is a file anybody can write in. A line whose path is empty, has a null character in it or does not
    /// start at a drive is not a file to look for, and asking Windows about it would stop the whole history.
    /// </summary>
    private static bool IsWholePath([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] string? path) =>
        !string.IsNullOrWhiteSpace(path) && !path.Contains('\0', StringComparison.Ordinal) && Path.IsPathFullyQualified(path);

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
