using System.IO.Compression;
using Stifinder.Preview.Content;
using Stifinder.Preview.Readers;

namespace Stifinder.Preview.Tests.Readers;

public sealed class OfficeReaderTests : IDisposable
{
    private readonly TempFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    private static CancellationToken None => TestContext.Current.CancellationToken;

    private static string TextOf(DocBlock block) => string.Concat(block.Spans.Select(span => span.Text));

    private static OfficeText Word(string path)
    {
        using var stream = File.OpenRead(path);
        return WordReader.Read(stream, None);
    }

    [Fact]
    public void Word_headings_text_and_page_count()
    {
        var document = Word(OfficeFiles.Word(_folder.Combine("a.docx"),
            OfficeFiles.Paragraph("Lejekontrakt", "<w:pStyle w:val=\"Titel\"/>")
            + OfficeFiles.Paragraph("Parter", "<w:pStyle w:val=\"Overskrift1\"/>")
            + "<w:p/>"
            + "<w:p><w:r><w:t>Almindelig </w:t></w:r><w:r><w:rPr><w:b/><w:i w:val=\"0\"/></w:rPr><w:t>fed</w:t></w:r><w:r><w:t> tekst</w:t><w:br/><w:t>ny linje</w:t></w:r></w:p>"));

        Assert.Equal([BlockKind.Heading, BlockKind.Heading, BlockKind.Paragraph], document.Blocks.Select(b => b.Kind));
        Assert.Equal("Lejekontrakt", TextOf(document.Blocks[0]));
        Assert.Equal("Almindelig fed tekst\nny linje", TextOf(document.Blocks[2]));
        Assert.Contains(document.Blocks[2].Spans, span => span is { Text: "fed", Style: SpanStyle.Bold });
        Assert.Equal(3, document.Pages);
        Assert.False(document.IsCut);
    }

    [Fact]
    public void Word_lists_count_and_start_over()
    {
        const string numbered = "<w:numPr><w:ilvl w:val=\"0\"/><w:numId w:val=\"2\"/></w:numPr>";
        const string deeper = "<w:numPr><w:ilvl w:val=\"1\"/><w:numId w:val=\"2\"/></w:numPr>";
        var document = Word(OfficeFiles.Word(_folder.Combine("a.docx"),
            OfficeFiles.Paragraph("a", numbered) + OfficeFiles.Paragraph("b", deeper) + OfficeFiles.Paragraph("c", deeper)
            + OfficeFiles.Paragraph("d", numbered) + OfficeFiles.Paragraph("e", deeper) + OfficeFiles.Paragraph("f", "<w:pStyle w:val=\"Liste\"/>")));

        Assert.Equal(["1.", "a.", "b.", "2.", "a.", "•"], document.Blocks.Select(b => b.Marker));
        Assert.Equal([0, 1, 1, 0, 1, 0], document.Blocks.Select(b => b.Level));
    }

    [Fact]
    public void Word_tables_text_boxes_and_deleted_text()
    {
        var document = Word(OfficeFiles.Word(_folder.Combine("a.docx"),
            "<w:tbl><w:tr><w:tc>" + OfficeFiles.Paragraph("A1") + OfficeFiles.Paragraph("mere") + "</w:tc><w:tc>" + OfficeFiles.Paragraph("B1") + "</w:tc></w:tr></w:tbl>"
            + "<w:p><w:r><w:t>Ydre</w:t></w:r><w:r><mc:AlternateContent><mc:Choice><w:txbxContent>" + OfficeFiles.Paragraph("Kasse") + "</w:txbxContent></mc:Choice><mc:Fallback><w:txbxContent>" + OfficeFiles.Paragraph("Kasse") + "</w:txbxContent></mc:Fallback></mc:AlternateContent></w:r></w:p>"
            + "<w:p><w:del><w:r><w:delText>væk</w:delText></w:r></w:del><w:r><w:instrText>PAGE</w:instrText><w:t>bliver</w:t></w:r></w:p>"));

        Assert.Equal(BlockKind.TableRow, document.Blocks[0].Kind);
        Assert.Equal(["A1\nmere", "B1"], document.Blocks[0].Cells!.Select(cell => string.Concat(cell.Select(span => span.Text))));
        Assert.Equal(["Kasse", "Ydre", "bliver"], document.Blocks.Skip(1).Select(TextOf));
    }

    [Fact]
    public void Word_links_to_the_web_only()
    {
        var document = Word(OfficeFiles.Word(_folder.Combine("a.docx"),
            "<w:p><w:hyperlink r:id=\"rId5\"><w:r><w:t>net</w:t></w:r></w:hyperlink><w:hyperlink r:id=\"rId6\"><w:r><w:t>program</w:t></w:r></w:hyperlink></w:p>"));

        Assert.Equal("https://example.com/", document.Blocks[0].Spans.Single(span => span.Text == "net").Link);
        Assert.Null(document.Blocks[0].Spans.Single(span => span.Text == "program").Link);
    }

    [Fact]
    public void A_very_long_document_is_cut()
    {
        var document = Word(OfficeFiles.Word(_folder.Combine("a.docx"), string.Concat(Enumerable.Repeat(OfficeFiles.Paragraph(new string('x', 1000)), 2000))));
        Assert.True(document.IsCut);
        Assert.InRange(document.Blocks.Sum(block => TextOf(block).Length), 100_000, 300_000);
    }

    [Fact]
    public void Xml_with_a_dtd_is_refused()
    {
        var path = OfficeFiles.Zip(_folder.Combine("a.docx"),
            ("_rels/.rels", OfficeFiles.Relations(("rId1", "officeDocument", "word/document.xml"))),
            ("word/document.xml", "<!DOCTYPE d [<!ENTITY a \"aaaaaaaaaa\"><!ENTITY b \"&a;&a;&a;&a;&a;&a;&a;&a;&a;&a;\">]><d>&b;</d>"));
        Assert.Throws<InvalidDataException>(() => Word(path));
    }

    [Fact]
    public void A_bomb_inside_a_document_stops()
    {
        var path = _folder.Combine("a.docx");
        using (var archive = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            using (var relations = new StreamWriter(archive.CreateEntry("_rels/.rels").Open()))
            {
                relations.Write(OfficeFiles.Relations(("rId1", "officeDocument", "word/document.xml")));
            }

            using var writer = new StreamWriter(archive.CreateEntry("word/document.xml").Open());
            writer.Write("<d xmlns:w=\"w\"><w:p><w:r><w:t>før</w:t></w:r></w:p>");
            var padding = "<w:x>" + new string(' ', 1024 * 1024) + "</w:x>";
            for (var i = 0; i < 80; i++)
            {
                writer.Write(padding);
            }
        }

        var watch = System.Diagnostics.Stopwatch.StartNew();
        var document = Word(path);

        Assert.True(document.IsCut);
        Assert.Equal("før", TextOf(document.Blocks[0]));
        Assert.True(watch.ElapsedMilliseconds < 5000);
    }

    [Fact]
    public void A_document_with_a_password_says_so()
    {
        var path = _folder.Combine("a.docx");
        File.WriteAllBytes(path, [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1, .. new byte[1000]]);
        var problem = Assert.Throws<PreviewProblemException>(() => Word(path));
        Assert.Equal("Filen er beskyttet med adgangskode eller gemt i et ældre format. Åbn filen for at se den.", problem.Message);
    }

    [Fact]
    public void Elements_inside_each_other_without_end_do_not_fill_the_memory()
    {
        // 30 KB on the disk. The reader has to remember every element that is still open, and before there was a limit
        // on how deep they may go, a file like this took gigabytes on the thread that shows the preview.
        var open = string.Concat(Enumerable.Repeat("<a>", 5_000_000));
        var path = OfficeFiles.Word(_folder.Combine("dyb.docx"), OfficeFiles.Paragraph("start") + open);
        var before = GC.GetAllocatedBytesForCurrentThread();

        var text = Word(path); // what came before the depth is still shown

        Assert.Equal("start", TextOf(Assert.Single(text.Blocks)));
        var megabytes = (GC.GetAllocatedBytesForCurrentThread() - before) / (1024 * 1024);
        Assert.True(megabytes < 100, $"{megabytes} MB");
    }

    [Fact]
    public void Elements_inside_each_other_are_not_let_through_in_a_part_that_is_skipped()
    {
        // The reader skips a drawing in one step. The step still has to go through everything inside it.
        var path = OfficeFiles.Word(_folder.Combine("dyb.docx"), OfficeFiles.Paragraph("start") + "<w:p><w:r><w:pict>" + string.Concat(Enumerable.Repeat("<a>", 5_000_000)));
        var before = GC.GetAllocatedBytesForCurrentThread();

        var text = Word(path);

        Assert.Equal("start", TextOf(text.Blocks[0]));
        var megabytes = (GC.GetAllocatedBytesForCurrentThread() - before) / (1024 * 1024);
        Assert.True(megabytes < 100, $"{megabytes} MB");
    }

    [Fact]
    public void Deep_nesting_is_refused()
    {
        var deep = string.Concat(Enumerable.Repeat("<w:p><w:r><w:txbxContent>", 20_000)) + string.Concat(Enumerable.Repeat("</w:txbxContent></w:r></w:p>", 20_000));
        Assert.Throws<InvalidDataException>(() => Word(OfficeFiles.Word(_folder.Combine("a.docx"), deep)));
    }

    [Fact]
    public void Excel_values_look_as_in_danish_excel()
    {
        var path = OfficeFiles.Excel(_folder.Combine("a.xlsx"),
            ("Budget", "<row r=\"1\"><c r=\"A1\" t=\"s\"><v>0</v></c><c r=\"B1\" t=\"s\"><v>1</v></c></row>"
                + "<row r=\"2\"><c r=\"A2\" t=\"s\"><v>2</v></c><c r=\"B2\"><v>5250.5</v></c><c r=\"D2\" s=\"1\"><v>46371</v></c></row>"
                + "<row r=\"9\"><c r=\"A9\" t=\"b\"><v>1</v></c><c r=\"B9\" s=\"3\"><v>0.25</v></c><c r=\"C9\" t=\"inlineStr\"><is><t>direkte</t></is></c><c r=\"D9\" s=\"2\"><v>46371</v></c><c r=\"E9\" s=\"5\"><v>46371.5</v></c><c r=\"F9\" s=\"4\"><v>1234.5</v></c><c r=\"G9\" t=\"e\"><v>#REF!</v></c></row>"),
            ("Tom", ""));

        using var stream = File.OpenRead(path);
        var workbook = ExcelReader.Read(stream, None);

        Assert.Equal(["Budget", "Tom"], workbook.Sheets.Select(sheet => sheet.Name));
        Assert.Equal(2, workbook.TotalSheets);
        var budget = workbook.Sheets[0];
        Assert.True(budget.HasPositions);
        Assert.Equal(["A", "B", "C", "D", "E", "F", "G"], budget.Header);
        Assert.Equal(["1", "Post", "Beløb"], budget.Rows[0]);
        Assert.Equal(["2", "Husleje", "5250,5", "", "15-12-2026"], budget.Rows[1]);
        Assert.Equal(["9", "SAND", "25 %", "direkte", "15-12-2026", "15-12-2026 12:00", "1.234,50", "#REF!"], budget.Rows[^1]);
        Assert.Empty(workbook.Sheets[1].Rows);
    }

    [Fact]
    public void A_big_sheet_is_cut()
    {
        var rows = string.Concat(Enumerable.Range(1, 5000).Select(i => $"<row r=\"{i}\"><c r=\"A{i}\"><v>{i}</v></c><c r=\"XFD{i}\"><v>1</v></c></row>"));
        using var stream = File.OpenRead(OfficeFiles.Excel(_folder.Combine("a.xlsx"), ("Stor", rows)));
        var sheet = ExcelReader.Read(stream, None).Sheets[0];
        Assert.True(sheet.IsCut);
        Assert.Equal(ExcelReader.MostRows, sheet.Rows.Count);
        Assert.Single(sheet.Header);
    }

    [Fact]
    public void Slides_come_in_the_order_of_the_show()
    {
        var path = OfficeFiles.PowerPoint(_folder.Combine("a.pptx"),
            OfficeFiles.Shape("body", "Punkt et", "Punkt to") + OfficeFiles.Shape("ctrTitle", "Velkommen") + OfficeFiles.Shape("sldNum", "1"),
            OfficeFiles.Shape("title", "Tak"));
        using var stream = File.OpenRead(path);
        var show = PowerPointReader.Read(stream, None);

        Assert.Equal(2, show.Pages);
        Assert.Equal(["Slide 1", "Velkommen", "Punkt et", "Punkt to", "Slide 2", "Tak"], show.Blocks.Select(TextOf));
        Assert.Equal([BlockKind.Label, BlockKind.Heading, BlockKind.ListItem, BlockKind.ListItem, BlockKind.Label, BlockKind.Heading], show.Blocks.Select(b => b.Kind));
    }

    [Fact]
    public void Broken_office_files_give_invalid_data_and_nothing_else()
    {
        byte[][] files =
        [
            File.ReadAllBytes(OfficeFiles.Word(_folder.Combine("a.docx"), OfficeFiles.Paragraph("hej"))),
            File.ReadAllBytes(OfficeFiles.Excel(_folder.Combine("a.xlsx"), ("a", "<row r=\"1\"><c r=\"A1\" t=\"s\"><v>99999999</v></c><c r=\"-\" t=\"s\" s=\"77\"><v>x</v></c><c s=\"2\"><v>1e300</v></c></row><row r=\"-4\"/>"))),
            File.ReadAllBytes(OfficeFiles.PowerPoint(_folder.Combine("a.pptx"), OfficeFiles.Shape("title", "x"))),
        ];
        Func<Stream, object>[] readers = [s => WordReader.Read(s, None), s => ExcelReader.Read(s, None), s => PowerPointReader.Read(s, None)];
        var random = new Random(5);
        for (var which = 0; which < 3; which++)
        {
            Assert.NotNull(readers[which](new MemoryStream(files[which])));
            for (var round = 0; round < 300; round++)
            {
                var bytes = (byte[])files[which].Clone();
                for (var i = 0; i < 1 + (round % 8); i++)
                {
                    bytes[random.Next(bytes.Length)] = (byte)random.Next(256);
                }

                try
                {
                    readers[which](new MemoryStream(bytes));
                }
                catch (Exception e) when (e is InvalidDataException or PreviewProblemException)
                {
                }
            }
        }
    }
}
