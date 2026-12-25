using System.IO.Compression;
using System.Text;
using Microsoft.Data.Sqlite;
using Stifinder.Core;

namespace Stifinder.Safety.Tests.Support;

/// <summary>
/// Looks for a text in the program's own data the way somebody with a copy of the folder would: in the raw bytes of
/// every file, and in every cell of the database, also when a cell is packed.
/// </summary>
public static class RawData
{
    private const int LargestCell = 32 * 1024 * 1024;

    private static readonly Encoding[] Encodings = [Encoding.UTF8, Encoding.Unicode, Encoding.BigEndianUnicode];

    /// <summary>Where the texts are found, in words for the test's message. Empty when they are nowhere.</summary>
    public static IReadOnlyList<string> Find(AppPaths paths, IEnumerable<string> texts)
    {
        var needles = texts.Distinct(StringComparer.Ordinal).SelectMany(text => Encodings.Select(encoding => (Text: text, Bytes: encoding.GetBytes(text)))).ToList();
        var found = new List<string>();
        foreach (var (name, file) in Tree.Files(paths.Root))
        {
            // The lock of the running index: always empty, and nobody else may open it, so there is nothing to look in.
            if (name.EndsWith(".laas", StringComparison.Ordinal))
            {
                continue;
            }

            using var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            Look(name, memory.ToArray());
        }

        foreach (var (place, content) in Cells(paths.IndexDatabase))
        {
            Look(place, content);
            foreach (var (method, unpacked) in Unpack(content))
            {
                Look($"{place} pakket med {method}", unpacked);
            }
        }

        return found;

        void Look(string place, byte[] content) =>
            found.AddRange(needles.Where(needle => content.AsSpan().IndexOf(needle.Bytes) >= 0).Select(needle => $"'{needle.Text}' i {place}"));
    }

    private static List<(string Place, byte[] Content)> Cells(string database)
    {
        var cells = new List<(string, byte[])>();
        if (!File.Exists(database) || !IsSqlite(database))
        {
            return cells;
        }

        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = database, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        connection.Open();
        foreach (var table in Names(connection))
        {
            using var command = connection.CreateCommand();
#pragma warning disable CA2100 // The names come from the database itself.
            command.CommandText = $"SELECT * FROM \"{table.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
#pragma warning restore CA2100
            try
            {
                using var reader = command.ExecuteReader();
                for (var row = 1; reader.Read(); row++)
                {
                    for (var i = 0; i < reader.FieldCount; i++)
                    {
                        var content = reader.GetValue(i) switch
                        {
                            byte[] bytes => bytes,
                            string text => Encoding.UTF8.GetBytes(text),
                            _ => null,
                        };
                        if (content is not null)
                        {
                            cells.Add(($"{table}.{reader.GetName(i)} række {row}", content));
                        }
                    }
                }
            }
            catch (SqliteException)
            {
                // A virtual table over something only the program knows. Its own tables behind it are read all the same.
            }
        }

        return cells;
    }

    private static bool IsSqlite(string file)
    {
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var start = new byte[16];
        return stream.ReadAtLeast(start, start.Length, throwOnEndOfStream: false) == start.Length && start.AsSpan().StartsWith("SQLite format 3"u8);
    }

    private static List<string> Names(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT name FROM sqlite_schema WHERE type = 'table'";
        using var reader = command.ExecuteReader();
        var names = new List<string>();
        while (reader.Read())
        {
            names.Add(reader.GetString(0));
        }

        return names;
    }

    private static IEnumerable<(string Method, byte[] Content)> Unpack(byte[] packed)
    {
        (string, Func<Stream, Stream>)[] methods =
        [
            ("gzip", stream => new GZipStream(stream, CompressionMode.Decompress)),
            ("zlib", stream => new ZLibStream(stream, CompressionMode.Decompress)),
            ("deflate", stream => new DeflateStream(stream, CompressionMode.Decompress)),
            ("brotli", stream => new BrotliStream(stream, CompressionMode.Decompress)),
        ];
        if (packed.Length < 8)
        {
            yield break;
        }

        foreach (var (name, open) in methods)
        {
            // Some programs write the length in front, so also try a little further in.
            foreach (var skip in new[] { 0, 1, 4, 8 })
            {
                if (TryUnpack(open, packed, skip) is { } content)
                {
                    yield return (name, content);
                }
            }
        }
    }

    private static byte[]? TryUnpack(Func<Stream, Stream> open, byte[] packed, int skip)
    {
        using var result = new MemoryStream();
        try
        {
            using var stream = open(new MemoryStream(packed, skip, packed.Length - skip));
            var buffer = new byte[64 * 1024];
            for (int read; result.Length < LargestCell && (read = stream.Read(buffer)) > 0;)
            {
                result.Write(buffer, 0, read);
            }
        }
        catch (Exception e) when (e is InvalidDataException or InvalidOperationException or IOException)
        {
            // Not packed this way, or not to the end. What came out is still worth a look.
        }

        return result.Length > 8 ? result.ToArray() : null;
    }
}
