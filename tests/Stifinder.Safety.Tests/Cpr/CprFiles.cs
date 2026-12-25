using System.Text;
using Stifinder.Fixtures;

namespace Stifinder.Safety.Tests.Cpr;

/// <summary>
/// Files where a CPR number is easy to miss: it is split over several pieces, stands in a corner of the format, or
/// only becomes ten digits when the file has been read. Each also has <see cref="Control"/> in its text.
/// </summary>
public static class CprFiles
{
    /// <summary>A word in every file, so a test can tell that the text was read at all.</summary>
    public const string Control = "kontrolord";

    public const string Number = "010203-1234";

    private const string Bare = "0102031234";

    private static readonly Dictionary<string, Action<string>> Makers = new(StringComparer.Ordinal)
    {
        ["almindelig.txt"] = Text($"{Control} Hans {Number} bor her"),
        ["uden streg.txt"] = Text($"{Control} Hans {Bare} bor her"),
        ["utf8 med mærke.txt"] = Text($"{Control} {Number}", new UTF8Encoding(true)),
        ["utf16.txt"] = Text($"{Control} {Number}", new UnicodeEncoding(false, true)),
        ["utf16 omvendt.txt"] = Text($"{Control} {Number}", new UnicodeEncoding(true, true)),
        ["utf16 uden mærke.txt"] = Text($"{Control} CPR {Number} er skrevet af et gammelt program", new UnicodeEncoding(false, false)),
        ["windows-1252.txt"] = path => File.WriteAllBytes(path, [.. Encoding.Latin1.GetBytes($"{Control} æøå 010203"), 0x96, .. "1234"u8]),
        ["kun gamle linjeskift.txt"] = Text($"{Control}\r010203-\r1234\r"),
        ["noter.md"] = Text($"# {Control}\n\n| Navn | CPR |\n|---|---|\n| Hans | **{Number}** |\n"),
        ["liste.csv"] = Text($"navn;cpr;by\n{Control};{Bare};Aalborg\n"),
        ["data.json"] = Text($"{{\"note\":\"{Control}\",\"cpr\":\"{Number}\",\"tal\":1102031234}}"),
        ["brev.eml"] = Text($"From: {Number}@eksempel.dk\r\nSubject: {Control}\r\n\r\nHej {Bare}\r\n"),
        ["program.log"] = Text($"2026-12-24 10:30:15 INFO {Control} login cpr={Bare} ok"),
        ["side.html"] = Text($"<html><head><title>{Control}</title></head><body><p>CPR {Number}</p></body></html>"),
        ["side med fed.html"] = Text($"<p>{Control} <b>010203</b>-<i>1234</i></p>"),
        ["side med tegnkoder.html"] = Text($"<p>{Control} 010203&#8209;1234 og 010203&ndash;1234 og 010203&nbsp;1234 og &#48;10203&#x2d;1234</p>"),
        ["side med skjult.html"] = Text($"<p>{Control}</p><input value=\"{Number}\"><!-- {Number} --><script>var cpr = '{Bare}';</script>"),
        ["brev.docx"] = path => OfficeFiles.Docx(path, Control, $"CPR {Number}"),
        ["brev i bidder.docx"] = path => OfficeFiles.DocxFromXml(path,
            $"<w:p><w:r><w:t>{Control} </w:t></w:r><w:r><w:t>0102</w:t></w:r><w:r><w:rPr><w:b/></w:rPr><w:t>03-12</w:t></w:r><w:r><w:t>34</w:t></w:r></w:p>"),
        ["brev med hård streg.docx"] = path => OfficeFiles.DocxFromXml(path,
            $"<w:p><w:r><w:t>{Control} 010203</w:t><w:noBreakHyphen/><w:t>1234</w:t></w:r></w:p>"),
        ["brev med blød streg.docx"] = path => OfficeFiles.DocxFromXml(path,
            $"<w:p><w:r><w:t>{Control} 010203</w:t><w:softHyphen/><w:t>1234</w:t></w:r></w:p>"),
        ["afsnit efter tal.docx"] = path => OfficeFiles.Docx(path, $"{Control} bilag 5", Number, "7 sider"),
        ["tabel.docx"] = path => OfficeFiles.DocxFromXml(path,
            $"<w:tbl><w:tr>{Cell(Control)}{Cell("500")}{Cell(Bare)}{Cell("42")}</w:tr></w:tbl>"),
        ["hoved og fod.docx"] = path => OfficeFiles.DocxFromXml(path,
            $"<w:p><w:r><w:t>{Control}</w:t></w:r></w:p>",
            OfficeFiles.WordPart("word/header1.xml", "hdr", $"Sagen om {Number}"),
            OfficeFiles.WordPart("word/footer1.xml", "ftr", Bare),
            OfficeFiles.WordPart("word/comments.xml", "comments", $"Husk {Number}"),
            OfficeFiles.WordPart("word/footnotes.xml", "footnotes", $"Se {Number}"),
            OfficeFiles.CoreProperties($"Journal {Number}")),
        ["løn.xlsx"] = path => OfficeFiles.Xlsx(path, ["navn", "cpr"], [Control, Number]),
        ["løn med tal ved siden af.xlsx"] = path => OfficeFiles.Xlsx(path, [Control, "500", Bare, "42"], ["17", Number, "3"]),
        ["løn som tal.xlsx"] = path => OfficeFiles.XlsxFromXml(path,
            $"<row r=\"1\"><c r=\"A1\" t=\"inlineStr\"><is><t>{Control}</t></is></c><c r=\"B1\"><v>7</v></c><c r=\"C1\"><v>1102031234</v></c><c r=\"D1\"><v>9</v></c></row>"),
        ["løn i bidder.xlsx"] = path => OfficeFiles.XlsxFromXml(path,
            "<row r=\"1\"><c r=\"A1\" t=\"s\"><v>0</v></c><c r=\"B1\" t=\"s\"><v>1</v></c></row>",
            $"<si><t>{Control}</t></si><si><r><t>0102</t></r><r><rPr><b/></rPr><t>03-1234</t></r></si>"),
        ["oplæg.pptx"] = path => OfficeFiles.Pptx(path, $"{Control}\nside 5\n{Number}\n7", Bare),
        ["oplæg med noter.pptx"] = path => OfficeFiles.PptxFromXml(path, [$"<a:p><a:r><a:t>{Control} 010203</a:t></a:r><a:r><a:t>-1234</a:t></a:r></a:p>"], $"Husk {Number}"),
        ["brev.pdf"] = path => PdfFiles.Lines(path, Control, $"CPR {Number}", "Venlig hilsen"),
        ["linjer der støder sammen.pdf"] = path => PdfFiles.Lines(path, Control, "Beløb 500", Bare, "42 kr.", Number, "7"),
        ["tankestreg.pdf"] = path => PdfFiles.Lines(path, Control, "CPR 010203\u20131234"),
        ["knebet.pdf"] = path => PdfFiles.FromContent(path,
            $"BT /F1 12 Tf 60 760 Td ({Control}) Tj 0 -18 Td [(CPR 01) -20 (02) 15 (03) -40 (-) -40 (12) 10 (34)] TJ ET"),
        ["hvert ciffer for sig.pdf"] = path => PdfFiles.FromContent(path, $"BT /F1 12 Tf 60 760 Td ({Control}) Tj ET {Placed(Number, 60, 14)}"),
        ["over to linjer.pdf"] = path => PdfFiles.Lines(path, Control, "CPR 010203-", "1234 er nummeret"),
    };

    public static TheoryData<string> Names => [.. Makers.Keys];

    public static void Make(string folder, string name) => Makers[name](Path.Combine(folder, name));

    /// <summary>The files where the comments, headers or hidden parts have the number. They may be left out, but not leaked.</summary>
    public static IEnumerable<string> AllNames => Makers.Keys;

    private static Action<string> Text(string content, Encoding? encoding = null) =>
        path => File.WriteAllText(path, content, encoding ?? new UTF8Encoding(false));

    private static string Cell(string text) => $"<w:tc><w:p><w:r><w:t>{text}</w:t></w:r></w:p></w:tc>";

    /// <summary>Each character drawn on its own, as programs that make forms do.</summary>
    private static string Placed(string text, int left, int step) =>
        string.Join(' ', text.Select((c, i) => $"BT /F1 12 Tf {left + (i * step)} 700 Td ({c}) Tj ET"));
}
