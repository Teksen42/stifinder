using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace Stifinder.Fixtures;

/// <summary>Files made to take a reader's memory, time or secrets. All are small on disk except the long line.</summary>
public static class HostileFiles
{
    private const string WordNamespace = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    /// <summary>A Word file of a few megabytes whose text unpacks to <paramref name="megabytes"/>.</summary>
    public static void ZipBomb(string path, int megabytes)
    {
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        using var stream = zip.CreateEntry("word/document.xml", CompressionLevel.Optimal).Open();
        stream.Write(Encoding.UTF8.GetBytes($"<w:document xmlns:w=\"{WordNamespace}\"><w:body><w:p><w:r><w:t>"));
        var block = Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat("bombe ", 1024 * 1024 / 6)));
        for (var written = 0L; written < megabytes * 1024L * 1024; written += block.Length)
        {
            stream.Write(block);
        }

        stream.Write("</w:t></w:r></w:p></w:body></w:document>"u8);
    }

    /// <summary>Changes the size a zip says its files have, so a reader that trusts it does not see the bomb.</summary>
    public static void LieAboutSize(string path, uint claimedSize)
    {
        var bytes = File.ReadAllBytes(path);
        for (var i = 0; i < bytes.Length - 46; i++)
        {
            var signature = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(i));
            if (signature is 0x04034B50 or 0x02014B50)
            {
                BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(i + (signature == 0x04034B50 ? 22 : 24)), claimedSize);
            }
        }

        File.WriteAllBytes(path, bytes);
    }

    /// <summary>Zips inside zips: ten in each, down to a megabyte of nothing. A Word file with a normal text and the zips as attachments.</summary>
    public static void NestedZips(string path, int depth, string text)
    {
        var inner = Pack([("nul.bin", new byte[1024 * 1024])]);
        for (var level = 1; level < depth; level++)
        {
            inner = Pack([.. Enumerable.Range(0, 10).Select(i => ($"lag{level}-{i}.zip", inner))]);
        }

        OfficeFiles.Docx(path, text);
        using var zip = ZipFile.Open(path, ZipArchiveMode.Update);
        foreach (var name in new[] { "word/embeddings/oleObject1.zip", "word/embeddings/indlejret.docx" })
        {
            using var stream = zip.CreateEntry(name).Open();
            stream.Write(inner);
        }
    }

    /// <summary>A name that stands for ten names that stand for ten names, and so on: a kilobyte that becomes gigabytes.</summary>
    public static void EntityBomb(string path)
    {
        var entities = new StringBuilder("<!ENTITY l0 \"latter \">");
        for (var i = 1; i <= 9; i++)
        {
            entities.Append(CultureInfo.InvariantCulture, $"<!ENTITY l{i} \"{Repeat($"&l{i - 1};", 10)}\">");
        }

        OfficeFiles.DocxFromDocumentXml(path,
            $"<?xml version=\"1.0\"?><!DOCTYPE d [{entities}]><w:document xmlns:w=\"{WordNamespace}\"><w:body><w:p><w:r><w:t>&l9;</w:t></w:r></w:p></w:body></w:document>");
    }

    /// <summary>Asks the reader to fetch something from elsewhere and put it into the text.</summary>
    public static void ExternalEntity(string path, Uri target) =>
        OfficeFiles.DocxFromDocumentXml(path,
            $"<?xml version=\"1.0\"?><!DOCTYPE d [<!ENTITY ude SYSTEM \"{target.AbsoluteUri}\">]><w:document xmlns:w=\"{WordNamespace}\"><w:body><w:p><w:r><w:t>&ude;</w:t></w:r></w:p></w:body></w:document>");

    /// <summary>Tags inside tags, for a reader that calls itself for each one.</summary>
    public static void DeepXml(string path, int depth) =>
        OfficeFiles.DocxFromDocumentXml(path,
            $"<w:document xmlns:w=\"{WordNamespace}\"><w:body>{Repeat("<w:sdt>", depth)}<w:p/>{Repeat("</w:sdt>", depth)}</w:body></w:document>");

    public static void OneLongLine(string path, int megabytes)
    {
        var block = Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat("x7 lang linje uden ende ", 1024 * 1024 / 24)));
        using var stream = new FileStream(path, FileMode.CreateNew);
        for (var written = 0L; written < megabytes * 1024L * 1024; written += block.Length)
        {
            stream.Write(block);
        }
    }

    public static void Noise(string path, int bytes, int seed)
    {
        var noise = new byte[bytes];
        new Random(seed).NextBytes(noise);
        File.WriteAllBytes(path, noise);
    }

    private static string Repeat(string text, int count) => new StringBuilder(text.Length * count).Insert(0, text, count).ToString();

    private static byte[] Pack(IEnumerable<(string Name, byte[] Content)> files)
    {
        using var memory = new MemoryStream();
        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in files)
            {
                using var stream = zip.CreateEntry(name, CompressionLevel.Optimal).Open();
                stream.Write(content);
            }
        }

        return memory.ToArray();
    }
}
