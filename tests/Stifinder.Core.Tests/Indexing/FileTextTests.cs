using System.IO.Compression;
using System.Text;
using Stifinder.Core.Indexing;

namespace Stifinder.Core.Tests.Indexing;

public sealed class FileTextTests : IDisposable
{
    private readonly TempFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    [Fact]
    public void Reads_a_pdf()
    {
        var path = _folder.WriteBytes("a.pdf", TestFiles.Pdf("Ansættelseskontrakt med Novafikt\nLøn og pension", "Side to handler om ferie"));

        var result = Read(path);

        Assert.Contains("Ansættelseskontrakt med Novafikt", result.Text, StringComparison.Ordinal);
        Assert.Contains("Løn og pension", result.Text, StringComparison.Ordinal);
        Assert.Contains("Side to handler om ferie", result.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void A_pdf_with_almost_no_text_should_be_read_as_a_picture()
    {
        Assert.True(Read(_folder.WriteBytes("scan.pdf", TestFiles.Pdf("1", "2", "3"))).LooksScanned);
        Assert.False(Read(_folder.WriteBytes("tekst.pdf", TestFiles.Pdf(string.Join('\n', Enumerable.Repeat("En helt almindelig linje med tekst", 5))))).LooksScanned);
    }

    [Fact]
    public void Reads_a_word_document_with_everything_around_it()
    {
        var path = _folder.WriteBytes("a.docx", TestFiles.Docx(
            TestFiles.Paragraph("Min kon", "trakt") +
            "<w:p><w:r><w:t>før</w:t><w:tab/><w:t>efter</w:t><w:br/><w:t>ny linje</w:t></w:r></w:p>" +
            "<w:p><w:r><w:t>0102</w:t></w:r><w:r><w:t>03</w:t><w:noBreakHyphen/><w:t>1234</w:t></w:r></w:p>" +
            "<w:p><w:r><w:delText>slettet</w:delText><w:instrText>PAGE</w:instrText></w:r></w:p>",
            ("word/header1.xml", TestFiles.Paragraph("Sidehoved")),
            ("word/footnotes.xml", TestFiles.Paragraph("Fodnote")),
            ("word/styles.xml", TestFiles.Paragraph("Typografi"))));

        var text = Read(path).Text;

        Assert.Contains("Min kontrakt\n", text, StringComparison.Ordinal);
        Assert.Contains("før efter\nny linje", text, StringComparison.Ordinal);
        Assert.Contains("[CPR]", text, StringComparison.Ordinal);
        Assert.Contains("Sidehoved", text, StringComparison.Ordinal);
        Assert.Contains("Fodnote", text, StringComparison.Ordinal);
        Assert.DoesNotContain("slettet", text, StringComparison.Ordinal);
        Assert.DoesNotContain("PAGE", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Typografi", text, StringComparison.Ordinal);
    }

    /// <summary>Forms often have a cell for each digit, and a row should be one line when it is shown.</summary>
    [Fact]
    public void Keeps_the_cells_of_a_table_on_one_line()
    {
        static string Row(string cell, string row, string text) => $"<w:{row}>{string.Concat(text.Split('|').Select(part => $"<w:{cell}>{TestFiles.Paragraph(part)}</w:{cell}>"))}</w:{row}>";
        var word = _folder.WriteBytes("a.docx", TestFiles.Docx($"<w:tbl>{Row("tc", "tr", "Navn|Test")}{Row("tc", "tr", "0|1|0|2|0|3|1|2|3|4")}</w:tbl>{TestFiles.Paragraph("Efter")}"));
        var open = _folder.WriteBytes("a.odt", TestFiles.Zip([("content.xml",
            "<x xmlns:t=\"t\"><t:table-row><t:table-cell><t:p>Navn</t:p></t:table-cell><t:table-cell><t:p>Test</t:p></t:table-cell></t:table-row><t:p>Efter</t:p></x>")]));
        var html = _folder.Write("a.html", "<table><tr><td><p>Navn</p></td><td><p>Test</p></td></tr><tr><td>010203</td><td><p>1234</p></td></tr></table><p>Efter</p>");

        Assert.Equal("Navn Test\n[CPR]\nEfter", Read(word).Text);
        Assert.Equal("Navn Test\nEfter", Read(open).Text);
        Assert.Equal("Navn Test\n[CPR]\nEfter", Read(html).Text);
    }

    [Fact]
    public void Reads_slides_in_order()
    {
        var path = _folder.WriteBytes("a.pptx", TestFiles.Pptx([.. Enumerable.Range(1, 11).Select(i => $"Slide {i}.")]));

        var text = Read(path).Text;

        Assert.True(text.IndexOf("Slide 2.", StringComparison.Ordinal) < text.IndexOf("Slide 10.", StringComparison.Ordinal));
        Assert.Contains("Slide 11.", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Reads_a_spreadsheet()
    {
        var path = _folder.WriteBytes("a.xlsx", TestFiles.Xlsx(
            ["Husleje", "Betalt"],
            "<row><c t=\"s\"><v>0</v></c><c><v>4250.5</v></c><c t=\"s\"><v>1</v></c><c t=\"inlineStr\"><is><t>direkte</t></is></c><c t=\"str\"><v>formel</v></c><c t=\"b\"><v>1</v></c></row>",
            "<row><c t=\"s\"><v>99</v></c><c><v>102031234</v></c></row><row><c><v>1.02031234E8</v></c></row><row><c><v>3112991234</v></c></row>"));

        var text = Read(path).Text;

        Assert.Contains("Husleje 4250.5 Betalt direkte formel", text, StringComparison.Ordinal);
        Assert.Contains("Ark nummer 2", text, StringComparison.Ordinal);
        Assert.Equal(3, text.Split("[CPR]").Length - 1); // stored as numbers, two of them without the leading zero
        Assert.DoesNotContain("1234", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("a.odt")]
    [InlineData("a.odp")]
    [InlineData("a.ods")]
    public void Reads_open_document_files(string name)
    {
        var path = _folder.WriteBytes(name, TestFiles.Zip([("content.xml",
            "<o:document-content xmlns:o=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\" xmlns:t=\"urn:oasis:names:tc:opendocument:xmlns:text:1.0\">" +
            "<t:h>Overskrift</t:h><t:p>To<t:s t:c=\"2\"/>ord<t:tab/>og <t:span>me</t:span>re</t:p></o:document-content>")]));

        Assert.Equal("Overskrift\nTo ord og mere", Read(path).Text);
    }

    [Fact]
    public void Reads_an_epub()
    {
        var path = _folder.WriteBytes("a.epub", TestFiles.Zip(
        [
            ("mimetype", "application/epub+zip"),
            ("OEBPS/kapitel1.xhtml", "<html><head><style>p{}</style></head><body><p>Kapitel <b>et</b></p></body></html>"),
            ("OEBPS/kapitel2.html", "<p>Kapitel to</p>"),
        ]));

        Assert.Equal("Kapitel et\nKapitel to", Read(path).Text);
    }

    [Fact]
    public void Reads_rtf()
    {
        var path = _folder.WriteBytes("a.rtf", Encoding.ASCII.GetBytes(
            @"{\rtf1\ansi\ansicpg1252\deff0{\fonttbl{\f0 Arial;}}{\colortbl;\red0\green0\blue0;}{\*\generator Riched20;}{\info{\title Skjult}}" +
            @"\pard\f0\fs24 K\'e6re l\u230?ser\par Linje \b to\b0 .\par 0102{\b 03}\_1234\par{\pict 0123456789abcdef}\{klammer\}}"));

        Assert.Equal("Kære læser\nLinje to.\n[CPR]\n{klammer}", Read(path).Text);
    }

    [Fact]
    public void Reads_html_without_code_and_tags()
    {
        var path = _folder.Write("a.html",
            "<!DOCTYPE html><html><head><title>Titlen</title><style>.a{color:red}</style><script>var a = '<p>nej</p>';</script></head>" +
            "<body><!-- kommentar --><h1>Bl&aring;b&aelig;r</h1><p>010203<b>-1234</b> &amp; mere</p><p title=\"a>b\">Slut</p><td>a</td><td>b</td></body></html>");

        Assert.Equal("Titlen\nBlåbær\n[CPR] & mere\nSlut\na b", Read(path).Text);
    }

    [Fact]
    public void Reads_a_mail()
    {
        var path = _folder.Write("a.eml", string.Join("\r\n",
            "From: =?utf-8?B?SsO4cmdlbg==?= <a@example.com>",
            "Subject: =?iso-8859-1?Q?L=F8nseddel_for?=",
            " =?iso-8859-1?Q?_maj?=",
            "Content-Type: multipart/mixed; boundary=\"graense\"",
            "",
            "--graense",
            "Content-Type: text/plain; charset=utf-8",
            "Content-Transfer-Encoding: quoted-printable",
            "",
            "K=C3=A6re kunde, dit nummer er 010203-=",
            "1234.",
            "--graense",
            "Content-Type: text/html; charset=utf-8",
            "Content-Transfer-Encoding: base64",
            "",
            Convert.ToBase64String(Encoding.UTF8.GetBytes("<p>Hilsen <b>banken</b></p>")),
            "--graense",
            "Content-Type: application/pdf",
            "Content-Transfer-Encoding: base64",
            "",
            "SGVtbWVsaWc=",
            "--graense--",
            ""));

        var text = Read(path).Text;

        Assert.Contains("Jørgen", text, StringComparison.Ordinal);
        Assert.Contains("Lønseddel for maj", text, StringComparison.Ordinal);
        Assert.Contains("Kære kunde, dit nummer er [CPR].", text, StringComparison.Ordinal);
        Assert.Contains("Hilsen banken", text, StringComparison.Ordinal);
        Assert.DoesNotContain("SGVtbWVsaWc", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Reads_a_notebook_without_its_pictures()
    {
        var path = _folder.Write("a.ipynb",
            """{"cells":[{"cell_type":"code","source":["import pandas\n","print(1)"],"outputs":[{"data":{"image/png":"iVBORw0KGgo","text/plain":["resultat"]}}]},{"source":"# Overskrift"}]}""");

        var text = Read(path).Text;

        Assert.Contains("import pandas\nprint(1)", text, StringComparison.Ordinal);
        Assert.Contains("resultat", text, StringComparison.Ordinal);
        Assert.Contains("# Overskrift", text, StringComparison.Ordinal);
        Assert.DoesNotContain("iVBOR", text, StringComparison.Ordinal);
    }

    public static TheoryData<string, byte[]> Encodings()
    {
        const string text = "Blåbærgrød på æøå";
        return new TheoryData<string, byte[]>
        {
            { "utf-8", Encoding.UTF8.GetBytes(text) },
            { "utf-8 med mærke", [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(text)] },
            { "utf-16", [0xFF, 0xFE, .. Encoding.Unicode.GetBytes(text)] },
            { "utf-16 big endian", [0xFE, 0xFF, .. Encoding.BigEndianUnicode.GetBytes(text)] },
            { "utf-16 uden mærke", Encoding.Unicode.GetBytes(text) },
            { "windows-1252", Encoding.Latin1.GetBytes(text) },
        };
    }

    [Theory]
    [MemberData(nameof(Encodings))]
    public void Reads_text_in_any_common_encoding(string encoding, byte[] content)
    {
        Assert.NotEmpty(encoding);
        Assert.Equal("Blåbærgrød på æøå", Read(_folder.WriteBytes("a.txt", content)).Text);
    }

    [Theory]
    [InlineData("a.csv", "Navn;Nr\nTest;102031234\nTest;0102031234\n")]
    [InlineData("a.tsv", "Navn\tNr\nTest\t102031234\nTest\t0102031234\n")]
    [InlineData("a.csv", "\"Navn\",\"Nr\"\n\"Test\",\"102031234\"\n\"Test\",\"010203-1234\"\n")]
    public void Masks_numbers_that_lost_their_zero_in_a_table(string name, string content)
    {
        var text = Read(_folder.Write(name, content)).Text;

        Assert.Equal(2, text.Split("[CPR]").Length - 1);
        Assert.DoesNotContain("1234", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Does_not_read_binary_files_with_a_text_name()
    {
        var content = new byte[5000];
        new Random(3).NextBytes(content);

        Assert.False(Read(_folder.WriteBytes("a.ts", content)).HasText);
    }

    [Fact]
    public void Does_not_read_generated_data()
    {
        var data = "[" + string.Join(',', Enumerable.Range(0, 30_000).Select(i => i * 7)) + "]";

        Assert.False(Read(_folder.Write("data.json", data)).HasText);
        Assert.False(Read(_folder.Write("data.txt", new string('x', 100_000))).HasText);
        Assert.True(Read(_folder.Write("afskrift.txt", string.Concat(Enumerable.Repeat("en lang tale uden linjeskift ", 4000)))).HasText);
        Assert.True(Read(_folder.Write("lille.json", "{\"navn\":\"Stifinder\"}")).HasText);
    }

    [Theory]
    [InlineData("package-lock.json")]
    [InlineData("yarn.lock")]
    [InlineData("pnpm-lock.yaml")]
    [InlineData("jquery.min.js")]
    [InlineData("site.min.css")]
    [InlineData("app.js.map")]
    [InlineData("film.mp4")]
    [InlineData("gammel.doc")]
    [InlineData("uden endelse")]
    public void Knows_the_files_it_does_not_read(string name) => Assert.Equal(FileReader.None, FileText.ReaderFor(name));

    [Fact]
    public void Stops_at_the_limit_and_leaves_no_half_number_at_the_cut()
    {
        var limits = new ReadLimits { MaxCharacters = 1000 };
        for (var shift = 0; shift < 14; shift++)
        {
            var content = new string('a', 1000 - shift) + " 010203-1234 " + new string('b', 5000);

            var text = FileText.Read(_folder.Write("a.txt", content), FileReader.Plain, limits, TestContext.Current.CancellationToken).Text;

            Assert.InRange(text.Length, 900, 1000);
            Assert.DoesNotContain("0102", text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Many_numbers_do_not_push_the_end_into_the_text()
    {
        // Masking makes the text shorter. What was cut in the middle must still not show.
        var limits = new ReadLimits { MaxCharacters = 1000 };
        var content = string.Concat(Enumerable.Repeat("010203-1234 ", 5000));

        var text = FileText.Read(_folder.Write("a.txt", content), FileReader.Plain, limits, TestContext.Current.CancellationToken).Text;

        Assert.DoesNotMatch(@"\d", text);
    }

    [Fact]
    public void A_zip_bomb_does_no_harm()
    {
        var path = _folder.Combine("bombe.docx");
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            using var stream = zip.CreateEntry("word/document.xml", CompressionLevel.Fastest).Open();
            stream.Write("<w:document xmlns:w=\"w\"><w:p><w:t>start</w:t></w:p>"u8);
            var spaces = new byte[1024 * 1024];
            Array.Fill(spaces, (byte)' ');
            for (var i = 0; i < 300; i++)
            {
                stream.Write(spaces);
            }
        }

        var limits = new ReadLimits { MaxUnpackedBytes = 20 * 1024 * 1024 };
        var before = GC.GetAllocatedBytesForCurrentThread();
        var result = FileText.Read(path, FileReader.Word, limits, TestContext.Current.CancellationToken);

        Assert.Equal("start", result.Text);
        Assert.True(GC.GetAllocatedBytesForCurrentThread() - before < 200 * 1024 * 1024);
    }

    [Fact]
    public void An_xml_bomb_is_refused()
    {
        var path = _folder.WriteBytes("a.docx", TestFiles.Zip([("word/document.xml",
            "<!DOCTYPE x [<!ENTITY a \"ha\"><!ENTITY b \"&a;&a;&a;\">]><w:document xmlns:w=\"w\"><w:p><w:t>&b;</w:t></w:p></w:document>")]));

        Assert.ThrowsAny<Exception>(() => Read(path));
    }

    [Theory]
    [InlineData("a.pdf")]
    [InlineData("a.docx")]
    [InlineData("a.xlsx")]
    [InlineData("a.pptx")]
    [InlineData("a.odt")]
    [InlineData("a.epub")]
    [InlineData("a.ipynb")]
    public void A_broken_file_throws_and_does_not_hang(string name) =>
        Assert.ThrowsAny<Exception>(() => Read(_folder.Write(name, "Det her er ikke en rigtig fil " + new string('x', 3000))));

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Damaged_documents_never_do_worse_than_throw(int seed)
    {
        var random = new Random(seed);
        var limits = new ReadLimits();
        byte[][] originals =
        [
            TestFiles.Pdf("Første side med tekst", "Anden side"),
            TestFiles.Docx(TestFiles.Paragraph("Hej med dig")),
            Encoding.ASCII.GetBytes(@"{\rtf1\ansi{\fonttbl{\f0 Arial;}}\pard Hej \'e6\u230? {\b fed}\par}"),
            Encoding.UTF8.GetBytes("<html><body><p>Hej</p><script>x</script><!-- a --></body></html>"),
            Encoding.UTF8.GetBytes("Subject: a\r\nContent-Type: multipart/mixed; boundary=x\r\n\r\n--x\r\n\r\nhej\r\n--x--"),
        ];
        FileReader[] readers = [FileReader.Pdf, FileReader.Word, FileReader.Rtf, FileReader.Html, FileReader.Mail];
        for (var round = 0; round < 60; round++)
        {
            for (var i = 0; i < originals.Length; i++)
            {
                var damaged = originals[i].ToArray();
                for (var hits = random.Next(1, 20); hits > 0; hits--)
                {
                    damaged[random.Next(damaged.Length)] = (byte)random.Next(256);
                }

                var path = _folder.WriteBytes("skadet.bin", random.Next(4) == 0 ? damaged[..random.Next(damaged.Length)] : damaged);
                using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                try
                {
                    FileText.Read(path, readers[i], limits, limit.Token);
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    // Refusing a damaged file is fine.
                }
            }
        }
    }

    [Fact]
    public void Deep_nesting_is_harmless()
    {
        Read(_folder.Write("a.rtf", @"{\rtf1 " + new string('{', 200_000) + "x"));
        Read(_folder.Write("a.html", string.Concat(Enumerable.Repeat("<div>", 200_000)) + "x"));
        Read(_folder.WriteBytes("a.docx", TestFiles.Docx(string.Concat(Enumerable.Repeat("<w:p>", 100_000)) + string.Concat(Enumerable.Repeat("</w:p>", 100_000)))));
        var mail = new StringBuilder("Content-Type: multipart/mixed; boundary=b0\r\n\r\n");
        for (var i = 0; i < 3000; i++)
        {
            mail.Append("--b").Append(i).Append("\r\nContent-Type: multipart/mixed; boundary=b").Append(i + 1).Append("\r\n\r\n");
        }

        Read(_folder.Write("a.eml", mail.ToString()));
        Assert.ThrowsAny<Exception>(() => Read(_folder.Write("a.ipynb", new string('[', 200_000))));
    }

    [Fact]
    public void Never_opens_a_file_that_is_only_in_the_cloud()
    {
        var path = _folder.Write("a.txt", "hemmelig");
        File.SetAttributes(path, FileAttributes.Offline);

        Assert.Throws<CloudOnlyException>(() => Read(path));
    }

    [Fact]
    public void Does_not_stand_in_the_way_of_other_programs()
    {
        var path = _folder.Write("a.txt", "hej");
        using var ours = SafeOpen.Read(path);

        File.WriteAllText(path, "ændret imens");
        File.Move(path, _folder.Combine("b.txt"));
        File.Delete(_folder.Combine("b.txt"));
    }

    [Fact]
    public void Stops_when_asked_to()
    {
        var path = _folder.WriteBytes("a.pdf", TestFiles.Pdf([.. Enumerable.Repeat("En side", 50)]));
        using var stopped = new CancellationTokenSource();
        stopped.Cancel();

        Assert.ThrowsAny<OperationCanceledException>(() => FileText.Read(path, FileReader.Pdf, new ReadLimits(), stopped.Token));
    }

    private static FileTextResult Read(string path) =>
        FileText.Read(path, FileText.ReaderFor(Path.GetFileName(path)), new ReadLimits(), TestContext.Current.CancellationToken);
}
