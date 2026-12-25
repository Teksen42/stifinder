using System.IO.Compression;
using System.Text;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;
using Windows.Data.Pdf;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace Stifinder.Core.Tests.Indexing;

/// <summary>Makes real PDF and Office files, so the tests need no files from outside.</summary>
internal static class TestFiles
{
    private const string Word = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private const string Drawing = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string Sheet = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    /// <summary>One page for each text. Lines are separated by \n.</summary>
    public static byte[] Pdf(params string[] pages)
    {
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        foreach (var text in pages)
        {
            var page = builder.AddPage(PageSize.A4);
            var y = 780;
            foreach (var line in text.Split('\n').Where(line => line.Length > 0))
            {
                page.AddText(line, 12, new PdfPoint(50, y), font);
                y -= 20;
            }
        }

        return builder.Build();
    }

    /// <summary>A PDF that is nothing but a picture on each page, as a scanner makes it.</summary>
    public static byte[] ScannedPdf(params byte[][] pngs)
    {
        var builder = new PdfDocumentBuilder();
        foreach (var png in pngs)
        {
            var page = builder.AddPage(PageSize.A4);
            page.AddPng(png, new PdfRectangle(0, 0, page.PageSize.Width, page.PageSize.Height));
        }

        return builder.Build();
    }

    /// <summary>A picture of a page with this text on it, as a photo or a scan of a letter.</summary>
    public static async Task<byte[]> PngAsync(string text)
    {
        using var pdf = new MemoryStream(Pdf(text));
        var document = await PdfDocument.LoadFromStreamAsync(pdf.AsRandomAccessStream());
        using var page = document.GetPage(0);
        using var picture = new InMemoryRandomAccessStream();
        await page.RenderToStreamAsync(picture, new PdfPageRenderOptions { DestinationWidth = 1600 });
        return await BytesAsync(picture);
    }

    /// <summary>A picture in one colour.</summary>
    public static async Task<byte[]> EmptyPngAsync(int width, int height)
    {
        using var picture = new InMemoryRandomAccessStream();
        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, picture);
        encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, (uint)width, (uint)height, 96, 96, new byte[width * height * 4]);
        await encoder.FlushAsync();
        return await BytesAsync(picture);
    }

    private static async Task<byte[]> BytesAsync(InMemoryRandomAccessStream stream)
    {
        using var copy = new MemoryStream();
        stream.Seek(0);
        await stream.AsStreamForRead().CopyToAsync(copy);
        return copy.ToArray();
    }

    public static byte[] Docx(string body, params (string Name, string Xml)[] more) => Zip(
    [
        ("word/document.xml", $"<w:document xmlns:w=\"{Word}\"><w:body>{body}</w:body></w:document>"),
        .. more.Select(part => (part.Name, $"<w:root xmlns:w=\"{Word}\">{part.Xml}</w:root>")),
    ]);

    public static string Paragraph(params string[] runs) => $"<w:p>{string.Concat(runs.Select(run => $"<w:r><w:t>{run}</w:t></w:r>"))}</w:p>";

    public static byte[] Pptx(params string[] slides) => Zip(
        [.. slides.Select((text, i) => ($"ppt/slides/slide{i + 1}.xml", $"<p:sld xmlns:p=\"urn:p\" xmlns:a=\"{Drawing}\"><a:p><a:r><a:t>{text}</a:t></a:r></a:p></p:sld>"))]);

    public static byte[] Xlsx(string[] sharedStrings, params string[] sheets) => Zip(
    [
        ("xl/workbook.xml", $"<workbook xmlns=\"{Sheet}\"><sheets>{string.Concat(sheets.Select((_, i) => $"<sheet name=\"Ark nummer {i + 1}\" sheetId=\"{i + 1}\"/>"))}</sheets></workbook>"),
        ("xl/sharedStrings.xml", $"<sst xmlns=\"{Sheet}\">{string.Concat(sharedStrings.Select(text => $"<si><t>{text}</t></si>"))}</sst>"),
        .. sheets.Select((rows, i) => ($"xl/worksheets/sheet{i + 1}.xml", $"<worksheet xmlns=\"{Sheet}\"><sheetData>{rows}</sheetData></worksheet>")),
    ]);

    public static byte[] Zip(IEnumerable<(string Name, string Text)> parts)
    {
        using var memory = new MemoryStream();
        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, text) in parts)
            {
                using var stream = zip.CreateEntry(name).Open();
                stream.Write(Encoding.UTF8.GetBytes(text));
            }
        }

        return memory.ToArray();
    }

    public static string WriteBytes(this TempFolder folder, string relativePath, byte[] content)
    {
        var path = folder.Write(relativePath);
        File.WriteAllBytes(path, content);
        return path;
    }
}
