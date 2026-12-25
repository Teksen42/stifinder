using System.IO.Compression;
using System.Text;
using Microsoft.Data.Sqlite;

namespace Stifinder.Safety.Tests.Support;

/// <summary>A search that finds nothing proves nothing, unless it can find something.</summary>
public sealed class RawDataTests : IDisposable
{
    private const string Secret = "010203-1234";
    private readonly Sandbox _box = new();

    public void Dispose() => _box.Dispose();

    [Fact]
    public void Finds_a_text_in_a_file_in_utf16()
    {
        File.WriteAllText(_box.Data.LogFile, $"linje med {Secret}", Encoding.Unicode);

        Assert.NotEmpty(RawData.Find(_box.Data, [Secret]));
    }

    [Theory]
    [InlineData("gzip")]
    [InlineData("zlib")]
    [InlineData("deflate")]
    [InlineData("brotli")]
    public void Finds_a_text_that_is_packed_in_the_database(string method)
    {
        using var packed = new MemoryStream();
        using (Stream stream = method switch
        {
            "gzip" => new GZipStream(packed, CompressionMode.Compress),
            "zlib" => new ZLibStream(packed, CompressionMode.Compress),
            "deflate" => new DeflateStream(packed, CompressionMode.Compress),
            _ => new BrotliStream(packed, CompressionMode.Compress),
        })
        {
            stream.Write(Encoding.UTF8.GetBytes($"Hans {Secret} {new string('a', 500)}"));
        }

        using (var connection = new SqliteConnection($"Data Source={_box.Data.IndexDatabase};Pooling=False"))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "CREATE TABLE tekst (id INTEGER, indhold BLOB); INSERT INTO tekst VALUES (1, $indhold)";
            command.Parameters.AddWithValue("$indhold", packed.ToArray());
            command.ExecuteNonQuery();
        }

        Assert.NotEmpty(RawData.Find(_box.Data, [Secret]));
    }
}
