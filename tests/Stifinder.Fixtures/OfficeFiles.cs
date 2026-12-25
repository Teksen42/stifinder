using System.IO.Compression;
using System.Security;
using System.Text;

namespace Stifinder.Fixtures;

/// <summary>Word, Excel and PowerPoint files with the smallest set of parts the real programs also accept.</summary>
public static class OfficeFiles
{
    private const string Word = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private const string Sheet = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string Slide = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string Drawing = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string Relations = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Head = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n";

    public static void Docx(string path, params string[] paragraphs) =>
        DocxFromXml(path, string.Concat(paragraphs.Select(text => $"<w:p><w:r><w:t xml:space=\"preserve\">{Escape(text)}</w:t></w:r></w:p>")));

    /// <param name="body">What goes inside w:body, so a test can split a word over several runs.</param>
    /// <param name="parts">More parts, for example word/header1.xml with the content of w:hdr.</param>
    public static void DocxFromXml(string path, string body, params (string Name, string Xml)[] parts) =>
        DocxFromDocumentXml(path, $"{Head}<w:document xmlns:w=\"{Word}\"><w:body>{body}</w:body></w:document>", parts);

    /// <param name="documentXml">The whole of word/document.xml, for files that are not well meant.</param>
    public static void DocxFromDocumentXml(string path, string documentXml, params (string Name, string Xml)[] parts)
    {
        using var zip = Create(path);
        Add(zip, "[Content_Types].xml", ContentTypes(
            [("/word/document.xml", "application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"), .. parts.Select(part => ("/" + part.Name, WordPartType(part.Name)))]));
        Add(zip, "_rels/.rels", Rels([("rId1", "officeDocument", "word/document.xml")]));
        Add(zip, "word/document.xml", documentXml);
        if (parts.Length > 0)
        {
            Add(zip, "word/_rels/document.xml.rels", Rels(
                [.. parts.Where(part => part.Name.StartsWith("word/", StringComparison.Ordinal))
                    .Select((part, index) => ($"rId{index + 10}", WordRelation(part.Name), part.Name["word/".Length..]))]));
        }

        foreach (var (name, xml) in parts)
        {
            Add(zip, name, xml);
        }
    }

    /// <summary>A part for <see cref="DocxFromXml"/>: a header, a footer, comments or footnotes with one paragraph.</summary>
    public static (string Name, string Xml) WordPart(string name, string element, string text) =>
        (name, $"{Head}<w:{element} xmlns:w=\"{Word}\">{Wrap(element, $"<w:p><w:r><w:t>{Escape(text)}</w:t></w:r></w:p>")}</w:{element}>");

    public static (string Name, string Xml) CoreProperties(string title) =>
        ("docProps/core.xml",
            $"{Head}<cp:coreProperties xmlns:cp=\"http://schemas.openxmlformats.org/package/2006/metadata/core-properties\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\"><dc:title>{Escape(title)}</dc:title></cp:coreProperties>");

    /// <summary>Text in shared strings, the way Excel saves it.</summary>
    public static void Xlsx(string path, params string[][] rows)
    {
        var strings = rows.SelectMany(row => row).Distinct(StringComparer.Ordinal).ToList();
        var shared = string.Concat(strings.Select(text => $"<si><t xml:space=\"preserve\">{Escape(text)}</t></si>"));
        var data = string.Concat(rows.Select((row, r) =>
            $"<row r=\"{r + 1}\">{string.Concat(row.Select((text, c) => $"<c r=\"{(char)('A' + c)}{r + 1}\" t=\"s\"><v>{strings.IndexOf(text)}</v></c>"))}</row>"));
        XlsxFromXml(path, data, shared);
    }

    public static void XlsxFromXml(string path, string rows, string sharedStrings = "", string sheetName = "Ark1")
    {
        using var zip = Create(path);
        Add(zip, "[Content_Types].xml", ContentTypes(
        [
            ("/xl/workbook.xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"),
            ("/xl/worksheets/sheet1.xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"),
            ("/xl/sharedStrings.xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.sharedStrings+xml"),
        ]));
        Add(zip, "_rels/.rels", Rels([("rId1", "officeDocument", "xl/workbook.xml")]));
        Add(zip, "xl/workbook.xml",
            $"{Head}<workbook xmlns=\"{Sheet}\" xmlns:r=\"{Relations}\"><sheets><sheet name=\"{Escape(sheetName)}\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>");
        Add(zip, "xl/_rels/workbook.xml.rels", Rels([("rId1", "worksheet", "worksheets/sheet1.xml"), ("rId2", "sharedStrings", "sharedStrings.xml")]));
        Add(zip, "xl/worksheets/sheet1.xml", $"{Head}<worksheet xmlns=\"{Sheet}\"><sheetData>{rows}</sheetData></worksheet>");
        Add(zip, "xl/sharedStrings.xml", $"{Head}<sst xmlns=\"{Sheet}\">{sharedStrings}</sst>");
    }

    /// <summary>One slide for each text; lines in a text become paragraphs.</summary>
    public static void Pptx(string path, params string[] slides) =>
        PptxFromXml(path, [.. slides.Select(text => string.Concat(text.Split('\n').Select(line => $"<a:p><a:r><a:t>{Escape(line)}</a:t></a:r></a:p>")))]);

    /// <param name="slides">What goes inside a:txBody for each slide.</param>
    /// <param name="notes">Speaker notes for the first slide.</param>
    public static void PptxFromXml(string path, IReadOnlyList<string> slides, string? notes = null)
    {
        using var zip = Create(path);
        var types = new List<(string, string)> { ("/ppt/presentation.xml", "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml") };
        types.AddRange(slides.Select((_, i) => ($"/ppt/slides/slide{i + 1}.xml", "application/vnd.openxmlformats-officedocument.presentationml.slide+xml")));
        if (notes is not null)
        {
            types.Add(("/ppt/notesSlides/notesSlide1.xml", "application/vnd.openxmlformats-officedocument.presentationml.notesSlide+xml"));
        }

        Add(zip, "[Content_Types].xml", ContentTypes(types));
        Add(zip, "_rels/.rels", Rels([("rId1", "officeDocument", "ppt/presentation.xml")]));
        Add(zip, "ppt/presentation.xml",
            $"{Head}<p:presentation xmlns:p=\"{Slide}\" xmlns:r=\"{Relations}\"><p:sldIdLst>{string.Concat(slides.Select((_, i) => $"<p:sldId id=\"{256 + i}\" r:id=\"rId{i + 1}\"/>"))}</p:sldIdLst></p:presentation>");
        Add(zip, "ppt/_rels/presentation.xml.rels", Rels([.. slides.Select((_, i) => ($"rId{i + 1}", "slide", $"slides/slide{i + 1}.xml"))]));
        for (var i = 0; i < slides.Count; i++)
        {
            Add(zip, $"ppt/slides/slide{i + 1}.xml", SlideXml("sld", slides[i]));
        }

        if (notes is not null)
        {
            Add(zip, "ppt/slides/_rels/slide1.xml.rels", Rels([("rId1", "notesSlide", "../notesSlides/notesSlide1.xml")]));
            Add(zip, "ppt/notesSlides/notesSlide1.xml", SlideXml("notes", $"<a:p><a:r><a:t>{Escape(notes)}</a:t></a:r></a:p>"));
        }
    }

    public static string Escape(string text) => SecurityElement.Escape(text);

    private static string SlideXml(string element, string body) =>
        $"{Head}<p:{element} xmlns:p=\"{Slide}\" xmlns:a=\"{Drawing}\"><p:cSld><p:spTree><p:sp><p:txBody>{body}</p:txBody></p:sp></p:spTree></p:cSld></p:{element}>";

    private static string Wrap(string element, string paragraph) => element switch
    {
        "comments" => $"<w:comment w:id=\"0\" w:author=\"Test\">{paragraph}</w:comment>",
        "footnotes" => $"<w:footnote w:id=\"2\">{paragraph}</w:footnote>",
        _ => paragraph,
    };

    private static string WordRelation(string name) => WordPartName(name) switch
    {
        "header" => "header",
        "footer" => "footer",
        "comments" => "comments",
        "footnotes" => "footnotes",
        _ => "package",
    };

    private static string WordPartType(string name) => WordPartName(name) switch
    {
        "core" => "application/vnd.openxmlformats-package.core-properties+xml",
        var part => $"application/vnd.openxmlformats-officedocument.wordprocessingml.{part}+xml",
    };

    private static string WordPartName(string name) => Path.GetFileNameWithoutExtension(name).TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9');

    private static string ContentTypes(IEnumerable<(string Part, string Type)> parts) =>
        $"{Head}<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/>{string.Concat(parts.Select(part => $"<Override PartName=\"{part.Part}\" ContentType=\"{part.Type}\"/>"))}</Types>";

    private static string Rels(IEnumerable<(string Id, string Type, string Target)> relations) =>
        $"{Head}<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">{string.Concat(relations.Select(relation => $"<Relationship Id=\"{relation.Id}\" Type=\"{Relations}/{relation.Type}\" Target=\"{relation.Target}\"/>"))}</Relationships>";

    private static ZipArchive Create(string path) => new(new FileStream(path, FileMode.CreateNew), ZipArchiveMode.Create);

    private static void Add(ZipArchive zip, string name, string text)
    {
        using var stream = zip.CreateEntry(name, CompressionLevel.Fastest).Open();
        stream.Write(Encoding.UTF8.GetBytes(text));
    }
}
