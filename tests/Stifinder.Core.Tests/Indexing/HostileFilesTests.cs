using System.IO.Compression;
using System.Text;
using Stifinder.Core.Indexing;

namespace Stifinder.Core.Tests.Indexing;

/// <summary>
/// Files made to hurt the program that reads them. All of them are small on the disk and harmless to everything else.
/// What is allocated is counted for the reading thread alone, so tests that run at the same time do not disturb.
/// </summary>
public sealed class HostileFilesTests : IDisposable
{
    private const long Megabyte = 1024 * 1024;
    private readonly TempFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    [Fact]
    public void Millions_of_elements_inside_each_other_do_not_fill_the_memory()
    {
        // 85 KB on the disk. Before the limit this took 5 GB and eleven seconds.
        var path = Packed("dyb.docx", "word/document.xml", part =>
        {
            part.Write("<w:document xmlns:w=\"w\"><w:p><w:r><w:t>start</w:t></w:r></w:p>"u8);
            var block = Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat("<a>", 100_000)));
            for (var i = 0; i < 300; i++)
            {
                part.Write(block);
            }
        });

        var (result, allocated) = Read(path, FileReader.Word);

        Assert.Equal("start", result.Text.Trim());
        Assert.True(allocated < 50 * Megabyte, $"{allocated / Megabyte} MB");
    }

    [Fact]
    public void An_open_document_with_elements_inside_each_other_does_not_fill_the_memory()
    {
        var path = Packed("dyb.odt", "content.xml", part =>
        {
            part.Write("<o xmlns:text=\"t\"><text:p>start</text:p>"u8);
            var block = Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat("<a>", 100_000)));
            for (var i = 0; i < 300; i++)
            {
                part.Write(block);
            }
        });

        var (result, allocated) = Read(path, FileReader.OpenDocument);

        Assert.Equal("start", result.Text.Trim());
        Assert.True(allocated < 50 * Megabyte, $"{allocated / Megabyte} MB");
    }

    [Fact]
    public void One_enormous_word_is_cut_and_not_gathered_in_the_memory()
    {
        var path = Packed("ord.docx", "word/document.xml", part =>
        {
            part.Write("<w:document xmlns:w=\"w\"><w:p><w:r><w:t>"u8);
            WriteFiller(part, 140, (byte)'a');
            part.Write("</w:t></w:r></w:p></w:document>"u8);
        });

        var (result, allocated) = Read(path, FileReader.Word);

        Assert.Equal(new ReadLimits().MaxCharacters, result.Text.Length);
        Assert.True(allocated < 100 * Megabyte, $"{allocated / Megabyte} MB");
    }

    [Fact]
    public void One_enormous_attribute_ends_the_part_and_keeps_what_was_read()
    {
        var path = Packed("attribut.docx", "word/document.xml", part =>
        {
            part.Write("<w:document xmlns:w=\"w\"><w:p><w:r><w:t>start</w:t></w:r></w:p><w:p a=\""u8);
            WriteFiller(part, 140, (byte)'a');
            part.Write("\"/></w:document>"u8);
        });

        var (result, allocated) = Read(path, FileReader.Word);

        Assert.Equal("start", result.Text.Trim());
        Assert.True(allocated < 200 * Megabyte, $"{allocated / Megabyte} MB");
    }

    [Fact]
    public void A_sheet_that_is_too_large_does_not_hide_the_next_one()
    {
        var path = _folder.Combine("ark.xlsx");
        using (var zip = new ZipArchive(File.Create(path), ZipArchiveMode.Create))
        {
            using (var first = zip.CreateEntry("xl/worksheets/sheet1.xml", CompressionLevel.Fastest).Open())
            {
                first.Write("<worksheet xmlns=\"s\"><sheetData><row><c t=\"str\"><v>foran</v></c></row>"u8);
                WriteFiller(first, 40, (byte)' ');
                first.Write("</sheetData></worksheet>"u8);
            }

            using var second = zip.CreateEntry("xl/worksheets/sheet2.xml").Open();
            second.Write("<worksheet xmlns=\"s\"><sheetData><row><c t=\"str\"><v>bagved</v></c></row></sheetData></worksheet>"u8);
        }

        var (result, _) = Read(path, FileReader.Spreadsheet);

        Assert.Contains("foran", result.Text, StringComparison.Ordinal);
        Assert.Contains("bagved", result.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Millions_of_open_groups_in_rtf_do_not_fill_the_memory()
    {
        var content = new byte[19 * Megabyte];
        Array.Fill(content, (byte)'{');
        @"{\rtf1 start\par "u8.CopyTo(content);
        var path = _folder.WriteBytes("dyb.rtf", content);

        var (result, allocated) = Read(path, FileReader.Rtf);

        Assert.Equal("start", result.Text.Trim());
        Assert.True(allocated < 3 * content.Length, $"{allocated / Megabyte} MB");
    }

    private static void WriteFiller(Stream stream, int megabytes, byte filler)
    {
        var block = new byte[Megabyte];
        Array.Fill(block, filler);
        for (var i = 0; i < megabytes; i++)
        {
            stream.Write(block);
        }
    }

    private string Packed(string name, string part, Action<Stream> write)
    {
        var path = _folder.Combine(name);
        using var zip = new ZipArchive(File.Create(path), ZipArchiveMode.Create);
        using var stream = zip.CreateEntry(part, CompressionLevel.Fastest).Open();
        write(stream);
        return path;
    }

    private static (FileTextResult Result, long Allocated) Read(string path, FileReader reader)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        var result = FileText.Read(path, reader, new ReadLimits(), TestContext.Current.CancellationToken);
        return (result, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}
