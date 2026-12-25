using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace Stifinder.Core.Indexing;

/// <summary>The words in Word, PowerPoint, Excel, OpenDocument and EPUB files. All of them are XML in a zip file.</summary>
internal static partial class OfficeText
{
    public static void ReadWord(Unpacker file, TextBuffer into)
    {
        var parts = file.Parts.Where(part => WordPart().IsMatch(part.FullName))
            .OrderBy(part => part.FullName.Contains("document", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .ThenBy(part => part.FullName, StringComparer.Ordinal)
            .ToList();
        Require(parts);
        ReadParts(file, parts, into);
    }

    public static void ReadSlides(Unpacker file, TextBuffer into)
    {
        var parts = file.Parts.Where(part => SlidePart().IsMatch(part.FullName))
            .OrderBy(part => part.FullName.Contains("notes", StringComparison.OrdinalIgnoreCase) ? 1 : 0)
            .ThenBy(part => Number(part.FullName))
            .ToList();
        Require(parts);
        ReadParts(file, parts, into);
    }

    public static void ReadOpenDocument(Unpacker file, TextBuffer into)
    {
        using var xml = file.OpenXml(file.Find("content.xml") ?? throw new InvalidDataException("No content."));
        var depth = 0; // inside a paragraph, where text counts
        while (!into.IsFull && Unpacker.Next(xml))
        {
            into.Check();
            switch (xml.NodeType)
            {
                case XmlNodeType.Element when xml.LocalName is "p" or "h":
                    if (!xml.IsEmptyElement)
                    {
                        depth++;
                    }

                    break;
                case XmlNodeType.Element when xml.LocalName is "s":
                    into.Append(' ');
                    break;
                case XmlNodeType.Element when xml.LocalName is "tab":
                    into.Append('\t');
                    break;
                case XmlNodeType.Element when xml.LocalName is "line-break":
                    into.Append('\n');
                    break;
                case XmlNodeType.EndElement when xml.LocalName is "p" or "h":
                    depth--;
                    into.Append('\n');
                    break;
                case XmlNodeType.EndElement when xml.LocalName is "table-cell":
                    into.EndCell();
                    break;
                case XmlNodeType.EndElement when xml.LocalName is "table-row":
                    into.EndLine();
                    break;
                case XmlNodeType.Text or XmlNodeType.Whitespace or XmlNodeType.SignificantWhitespace or XmlNodeType.CDATA when depth > 0:
                    AppendValue(xml, into);
                    break;
            }
        }
    }

    public static void ReadEpub(Unpacker file, TextBuffer into)
    {
        const int LargestChapter = 8 * 1024 * 1024;
        var chapters = file.Parts.Where(part => part.FullName.EndsWith("html", StringComparison.OrdinalIgnoreCase) || part.FullName.EndsWith(".htm", StringComparison.OrdinalIgnoreCase)).ToList();
        Require(chapters);
        foreach (var chapter in chapters)
        {
            if (into.IsFull)
            {
                return;
            }

            HtmlText.Read(TextDecoder.Decode(file.ReadAll(chapter, LargestChapter)) ?? "", into);
            into.EndLine();
        }
    }

    public static void ReadSpreadsheet(Unpacker file, TextBuffer into)
    {
        var sheets = file.Parts.Where(part => SheetPart().IsMatch(part.FullName)).OrderBy(part => Number(part.FullName)).ToList();
        Require(sheets);
        ReadSheetNames(file, into);
        var shared = ReadSharedStrings(file);
        foreach (var sheet in sheets)
        {
            try
            {
                using var xml = file.OpenXml(sheet);
                ReadSheet(xml, shared, into);
            }
            catch (PartTooLargeException)
            {
                into.EndLine(); // the next sheet gets its turn
            }
        }
    }

    /// <summary>Word and PowerPoint share the parts that matter: text in "t", paragraphs in "p".</summary>
    private static void ReadParts(Unpacker file, IEnumerable<ZipArchiveEntry> parts, TextBuffer into)
    {
        foreach (var part in parts)
        {
            try
            {
                ReadPart(file, part, into);
            }
            catch (PartTooLargeException)
            {
                // What was read of this part is kept, and the next one gets its turn.
            }

            into.Append('\n');
        }
    }

    private static void ReadPart(Unpacker file, ZipArchiveEntry part, TextBuffer into)
    {
        using var xml = file.OpenXml(part);
        var inText = false;
        while (!into.IsFull && Unpacker.Next(xml))
        {
            into.Check();
            switch (xml.NodeType)
            {
                case XmlNodeType.Element:
                    switch (xml.LocalName)
                    {
                        case "t":
                            inText = !xml.IsEmptyElement;
                            break;
                        case "tab" when xml.AttributeCount == 0: // with attributes it is a tab stop in a style
                            into.Append('\t');
                            break;
                        case "br" or "cr":
                            into.Append('\n');
                            break;
                        case "noBreakHyphen":
                            into.Append('-');
                            break;
                        case "p" when xml.IsEmptyElement:
                            into.Append('\n');
                            break;
                        case "Fallback":
                            SkipElement(xml, into); // the same text once more, for older programs
                            break;
                    }

                    break;
                case XmlNodeType.EndElement:
                    inText = false;
                    switch (xml.LocalName)
                    {
                        case "p":
                            into.Append('\n');
                            break;
                        case "tc":
                            into.EndCell();
                            break;
                        case "tr":
                            into.EndLine();
                            break;
                    }

                    break;
                case XmlNodeType.Text or XmlNodeType.Whitespace or XmlNodeType.SignificantWhitespace or XmlNodeType.CDATA when inText:
                    AppendValue(xml, into);
                    break;
            }
        }
    }

    /// <summary>The text the reader stands on, a piece at a time, so one enormous text is never held as a whole.</summary>
    private static void AppendValue(XmlReader xml, TextBuffer into)
    {
        if (!xml.CanReadValueChunk)
        {
            into.Append(xml.Value);
            return;
        }

        var piece = System.Buffers.ArrayPool<char>.Shared.Rent(8 * 1024);
        try
        {
            int read;
            while (!into.IsFull && (read = xml.ReadValueChunk(piece, 0, piece.Length)) > 0)
            {
                into.Append(piece.AsSpan(0, read));
            }
        }
        finally
        {
            System.Buffers.ArrayPool<char>.Shared.Return(piece);
        }
    }

    /// <summary>Moves to the end of the element, so the next Read goes on after it.</summary>
    private static void SkipElement(XmlReader xml, TextBuffer into)
    {
        if (xml.IsEmptyElement)
        {
            return;
        }

        var depth = xml.Depth;
        while (Unpacker.Next(xml) && !(xml.NodeType == XmlNodeType.EndElement && xml.Depth == depth))
        {
            into.Check();
        }
    }

    private static void ReadSheetNames(Unpacker file, TextBuffer into)
    {
        if (file.Find("xl/workbook.xml") is not { } workbook)
        {
            return;
        }

        try
        {
            using var xml = file.OpenXml(workbook);
            while (Unpacker.Next(xml))
            {
                if (xml.NodeType == XmlNodeType.Element && xml.LocalName == "sheet" && xml.GetAttribute("name") is { } name)
                {
                    into.Append(name);
                    into.Append('\n');
                }
            }
        }
        catch (PartTooLargeException)
        {
            // The sheets themselves can still be read.
        }
    }

    private static List<string> ReadSharedStrings(Unpacker file)
    {
        const int MostCharacters = 20_000_000;
        var strings = new List<string>();
        if (file.Find("xl/sharedStrings.xml") is not { } part)
        {
            return strings;
        }

        var text = new StringBuilder();
        var total = 0;
        var inText = false;
        try
        {
            using var xml = file.OpenXml(part);
            while (total < MostCharacters && Unpacker.Next(xml))
            {
                switch (xml.NodeType)
                {
                    case XmlNodeType.Element when xml.LocalName == "si":
                        text.Clear();
                        if (xml.IsEmptyElement)
                        {
                            strings.Add("");
                        }

                        break;
                    case XmlNodeType.Element:
                        inText = xml.LocalName == "t" && !xml.IsEmptyElement;
                        break;
                    case XmlNodeType.EndElement:
                        inText = false;
                        if (xml.LocalName == "si")
                        {
                            strings.Add(text.ToString());
                            total += text.Length + 1;
                        }

                        break;
                    case XmlNodeType.Text or XmlNodeType.Whitespace or XmlNodeType.SignificantWhitespace or XmlNodeType.CDATA when inText:
                        text.Append(xml.Value);
                        break;
                }
            }
        }
        catch (PartTooLargeException)
        {
            // The cells that point further in stay empty.
        }

        return strings;
    }

    private static void ReadSheet(XmlReader xml, List<string> shared, TextBuffer into)
    {
        var type = "";
        var inValue = false;
        while (!into.IsFull && Unpacker.Next(xml))
        {
            into.Check();
            switch (xml.NodeType)
            {
                case XmlNodeType.Element:
                    if (xml.LocalName == "c")
                    {
                        type = xml.GetAttribute("t") ?? "n";
                    }

                    inValue = xml.LocalName is "v" or "t" && !xml.IsEmptyElement;
                    break;
                case XmlNodeType.EndElement:
                    inValue = false;
                    if (xml.LocalName == "c")
                    {
                        into.Append('\t');
                    }
                    else if (xml.LocalName == "row")
                    {
                        into.Append('\n');
                    }

                    break;
                case XmlNodeType.Text or XmlNodeType.SignificantWhitespace or XmlNodeType.CDATA when inValue:
                    into.Append(CellText(type, xml.Value, shared));
                    break;
            }
        }
    }

    private static string CellText(string type, string value, List<string> shared) => type switch
    {
        "s" => int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var index) && index < shared.Count ? CprMasker.RestoreLeadingZero(shared[index]) : "",
        "b" or "e" => "", // TRUE and #REF! are nothing to search for
        "n" => NumberText(value),
        _ => CprMasker.RestoreLeadingZero(value),
    };

    /// <summary>Large whole numbers can be written as 1.02E+08 in the file. They have to look like themselves to be masked.</summary>
    private static string NumberText(string value)
    {
        const double LargestExact = 1e15;
        return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && Math.Abs(number) < LargestExact && number == Math.Floor(number)
            ? CprMasker.RestoreLeadingZero(((long)number).ToString(CultureInfo.InvariantCulture))
            : value;
    }

    private static void Require(List<ZipArchiveEntry> parts)
    {
        if (parts.Count == 0)
        {
            throw new InvalidDataException("The parts with text are missing.");
        }
    }

    private static int Number(string name) =>
        int.TryParse(LastNumber().Match(name).ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : 0;

    [GeneratedRegex(@"^word/(document|header|footer|footnotes|endnotes|comments)\d*\.xml$", RegexOptions.IgnoreCase)]
    private static partial Regex WordPart();

    [GeneratedRegex(@"^ppt/(slides/slide|notesSlides/notesSlide)\d+\.xml$", RegexOptions.IgnoreCase)]
    private static partial Regex SlidePart();

    [GeneratedRegex(@"^xl/worksheets/[^/]+\.xml$", RegexOptions.IgnoreCase)]
    private static partial Regex SheetPart();

    [GeneratedRegex(@"\d+(?=\.xml$)", RegexOptions.IgnoreCase)]
    private static partial Regex LastNumber();
}
