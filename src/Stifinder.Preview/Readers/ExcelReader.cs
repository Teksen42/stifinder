using System.Globalization;
using System.IO;
using System.Text;
using System.Xml;
using Stifinder.Preview.Content;
using static Stifinder.Core.Text.Speech;

namespace Stifinder.Preview.Readers;

internal sealed record Workbook(IReadOnlyList<TableSheet> Sheets, int TotalSheets);

/// <summary>The first rows of the first sheets, as the saved values. Formulas are not calculated.</summary>
internal sealed class ExcelReader
{
    public const int MostRows = 300;
    public const int MostColumns = 40;
    private const int MostSheets = 8;
    private const int LongestCell = 500;


    private readonly OfficePackage _package;
    private readonly List<string> _formats = [];
    private readonly Dictionary<int, string> _strings = [];
    private bool _from1904;

    private ExcelReader(OfficePackage package) => _package = package;

    public static Workbook Read(Stream stream, CancellationToken cancellationToken) =>
        OfficePackage.Read(stream, package => new ExcelReader(package).Read(), cancellationToken);

    private Workbook Read()
    {
        var main = _package.MainPart();
        var relations = _package.Relations(main);
        var sheets = ReadSheetList(main);
        if (PartOf("/styles") is { } styles)
        {
            ReadFormats(styles);
        }

        var raw = new List<(string Name, List<RawRow> Rows, bool IsCut)>();
        foreach (var (name, id) in sheets)
        {
            if (raw.Count < MostSheets && relations.TryGetValue(id, out var relation) && relation.Type.EndsWith("/worksheet", StringComparison.Ordinal))
            {
                var (rows, isCut) = ReadRows(relation.Target);
                raw.Add((name, rows, isCut));
            }
        }

        // Shared texts are read last, so only the ones that are shown are kept.
        if (PartOf("/sharedStrings") is { } strings)
        {
            var needed = raw.SelectMany(sheet => sheet.Rows).SelectMany(row => row.Cells).Where(cell => cell.IsShared).Select(cell => Index(cell.Value)).ToHashSet();
            ReadStrings(strings, needed);
        }

        return new Workbook([.. raw.Select(sheet => ToSheet(sheet.Name, sheet.Rows, sheet.IsCut))], sheets.Count);

        string? PartOf(string type) => relations.Values.FirstOrDefault(relation => relation.Type.EndsWith(type, StringComparison.Ordinal))?.Target;
    }

    private List<(string Name, string Id)> ReadSheetList(string main)
    {
        var sheets = new List<(string, string)>();
        using var reader = _package.OpenPart(main) ?? throw new InvalidDataException(Say("Regnearket mangler sit indhold.", "The spreadsheet has no contents."));
        while (_package.Next(reader) && sheets.Count < 1000)
        {
            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            if (reader.LocalName == "workbookPr")
            {
                _from1904 = reader.GetAttribute("date1904") is "1" or "true";
            }
            else if (reader.LocalName == "sheet" && reader.GetAttribute("state") is null or "visible" && reader.LocalName == "sheet")
            {
                var name = reader.GetAttribute("name") ?? "";
                var id = "";
                while (reader.MoveToNextAttribute())
                {
                    id = reader.LocalName == "id" ? reader.Value : id;
                }

                sheets.Add((ForScreen.Name(name), id));
            }
        }

        return sheets;
    }

    private void ReadFormats(string part)
    {
        var codes = new Dictionary<int, string>();
        var inCells = false;
        using var reader = _package.OpenPart(part);
        while (reader is not null && _package.Next(reader) && _formats.Count < 70_000)
        {
            if (reader.LocalName == "cellXfs")
            {
                inCells = reader.NodeType == XmlNodeType.Element && !reader.IsEmptyElement;
            }
            else if (reader is { NodeType: XmlNodeType.Element, LocalName: "numFmt" })
            {
                codes[Index(reader.GetAttribute("numFmtId"))] = reader.GetAttribute("formatCode") ?? "";
            }
            else if (inCells && reader is { NodeType: XmlNodeType.Element, LocalName: "xf" })
            {
                var id = Index(reader.GetAttribute("numFmtId"));
                _formats.Add(codes.GetValueOrDefault(id) ?? BuiltIn(id));
            }
        }
    }

    private static string BuiltIn(int id) => id switch
    {
        2 or 4 or 7 or 8 or 39 or 40 or 44 => "#,##0.00",
        3 or 5 or 6 or 37 or 38 or 42 => "#,##0",
        9 => "0%",
        10 => "0.00%",
        >= 14 and <= 17 => "dd-mm-yyyy",
        >= 18 and <= 21 or >= 45 and <= 47 => "hh:mm",
        22 => "dd-mm-yyyy hh:mm",
        _ => "",
    };

    private (List<RawRow> Rows, bool IsCut) ReadRows(string part)
    {
        var rows = new List<RawRow>();
        var isCut = false;
        using var reader = _package.OpenPart(part);
        if (reader is null)
        {
            return (rows, false);
        }

        try
        {
            RawRow? row = null;
            var number = 0;
            _package.Next(reader);
            while (!reader.EOF)
            {
                if (reader is { NodeType: XmlNodeType.Element, LocalName: "row" })
                {
                    if (rows.Count == MostRows)
                    {
                        return (rows, true);
                    }

                    number = Index(reader.GetAttribute("r")) is > 0 and var given ? given : number + 1;
                    row = new RawRow(number, []);
                    rows.Add(row);
                }
                else if (row is not null && reader is { NodeType: XmlNodeType.Element, LocalName: "c" })
                {
                    // The cell reader stops on the tag after the cell.
                    isCut |= !ReadCell(reader, row);
                    continue;
                }
                else if (reader is { NodeType: XmlNodeType.EndElement, LocalName: "sheetData" })
                {
                    break;
                }

                _package.Next(reader);
            }
        }
        catch (Exception e) when (e is LimitReachedException or XmlException && rows.Count > 0)
        {
            isCut = true;
        }

        return (rows, isCut);
    }

    /// <returns>False when the cell is outside the columns we show.</returns>
    private static bool ReadCell(XmlReader reader, RawRow row)
    {
        var column = ColumnNames.IndexOf(reader.GetAttribute("r")) is >= 0 and var given ? given : row.Cells.Count == 0 ? 0 : row.Cells[^1].Column + 1;
        var type = reader.GetAttribute("t") ?? "n";
        var style = reader.GetAttribute("s") is { } text ? Index(text) : -1;
        var value = new StringBuilder();
        if (reader.IsEmptyElement)
        {
            reader.Read();
            return true;
        }

        var depth = reader.Depth;
        reader.Read();
        while (!reader.EOF && reader.Depth > depth)
        {
            if (reader.NodeType == XmlNodeType.Element && reader.LocalName is "f" or "rPh")
            {
                reader.Skip();
                continue;
            }

            if (reader.NodeType is XmlNodeType.Text or XmlNodeType.SignificantWhitespace && value.Length < LongestCell)
            {
                value.Append(reader.Value.AsSpan(0, Math.Min(reader.Value.Length, LongestCell)));
            }

            reader.Read();
        }

        reader.Read();
        if (value.Length == 0)
        {
            return true;
        }

        if (column >= MostColumns)
        {
            return false;
        }

        row.Cells.Add(new RawCell(column, type, style, value.ToString()));
        return true;
    }

    private void ReadStrings(string part, HashSet<int> needed)
    {
        if (needed.Count == 0)
        {
            return;
        }

        var last = needed.Max();
        var index = -1;
        var text = new StringBuilder();
        try
        {
            using var reader = _package.OpenPart(part);
            if (reader is null)
            {
                return;
            }

            _package.Next(reader);
            while (!reader.EOF)
            {
                if (reader is { NodeType: XmlNodeType.Element, LocalName: "si" })
                {
                    index++;
                    text.Clear();
                }
                else if (reader is { NodeType: XmlNodeType.Element, LocalName: "rPh" })
                {
                    reader.Skip();
                    continue;
                }
                else if (reader.NodeType is XmlNodeType.Text or XmlNodeType.SignificantWhitespace && text.Length < LongestCell && needed.Contains(index))
                {
                    text.Append(reader.Value.AsSpan(0, Math.Min(reader.Value.Length, LongestCell)));
                }
                else if (reader is { NodeType: XmlNodeType.EndElement, LocalName: "si" })
                {
                    if (needed.Contains(index))
                    {
                        _strings[index] = text.ToString();
                    }

                    if (index >= last)
                    {
                        return;
                    }
                }

                _package.Next(reader);
            }
        }
        catch (Exception e) when (e is LimitReachedException or XmlException)
        {
            // The texts found so far are used, and the rest of the cells are empty.
        }
    }

    private TableSheet ToSheet(string name, List<RawRow> rawRows, bool isCut)
    {
        var rows = new List<IReadOnlyList<string>>();
        var before = 0;
        foreach (var raw in rawRows)
        {
            var cells = new List<string>();
            foreach (var cell in raw.Cells)
            {
                while (cells.Count < cell.Column)
                {
                    cells.Add("");
                }

                if (cells.Count == cell.Column)
                {
                    cells.Add(ForScreen.Text(Format(cell).ReplaceLineEndings(" ")));
                }
            }

            if (cells.Count == 0)
            {
                continue;
            }

            // One empty row between two parts of a sheet is worth showing. A thousand are not.
            if (before > 0 && raw.Number > before + 1)
            {
                rows.Add([(before + 1).ToString(CultureInfo.InvariantCulture)]);
            }

            before = raw.Number;
            rows.Add([raw.Number.ToString(CultureInfo.InvariantCulture), .. cells]);
        }

        var isShortened = rows.Count > MostRows;
        rows = isShortened ? rows[..MostRows] : rows;
        var width = rows.Count == 0 ? 0 : rows.Max(row => row.Count) - 1;
        return new TableSheet(name, [.. Enumerable.Range(0, width).Select(ColumnNames.Of)], rows, HasPositions: true, isCut || isShortened);
    }

    private string Format(RawCell cell)
    {
        if (cell.IsShared)
        {
            return _strings.GetValueOrDefault(Index(cell.Value), "");
        }

        if (cell.Type == "b")
        {
            return cell.Value == "1" ? "SAND" : "FALSK";
        }

        if (cell.Type != "n" || !double.TryParse(cell.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) || !double.IsFinite(number))
        {
            return cell.Value;
        }

        var code = cell.Style >= 0 && cell.Style < _formats.Count ? _formats[cell.Style] : "";
        var (hasDate, hasTime) = DateParts(code);
        if ((hasDate || hasTime) && number is >= 0 and < 2_958_466)
        {
            var time = DateTime.FromOADate(number + (_from1904 ? 1462 : 0));
            return time.ToString(hasDate && hasTime ? "dd-MM-yyyy HH\\:mm" : hasDate ? "dd-MM-yyyy" : "HH\\:mm", Culture);
        }

        var decimals = Decimals(code);
        if (code.Contains('%', StringComparison.Ordinal))
        {
            return (number * 100).ToString("N" + decimals, Culture) + Say(" %", "%");
        }

        if (code.Contains('0', StringComparison.Ordinal))
        {
            return number.ToString((code.Contains(',', StringComparison.Ordinal) ? "N" : "F") + decimals, Culture);
        }

        return number.ToString("G15", Culture);
    }

    private static int Decimals(string code)
    {
        var point = code.IndexOf('.', StringComparison.Ordinal);
        var count = 0;
        while (point >= 0 && point + 1 + count < code.Length && code[point + 1 + count] is '0' or '#' && count < 6)
        {
            count++;
        }

        return count;
    }

    /// <summary>Whether a number format is a date, a time or both. Text in quotes and [brackets] does not count.</summary>
    private static (bool Date, bool Time) DateParts(string code)
    {
        bool date = false, time = false;
        var end = '\0';
        for (var i = 0; i < code.Length; i++)
        {
            var letter = char.ToLowerInvariant(code[i]);
            if (end != '\0')
            {
                end = letter == end ? '\0' : end;
            }
            else if (letter is '"' or '[')
            {
                end = letter == '"' ? '"' : ']';
            }
            else if (letter is '\\' or '_' or '*')
            {
                i++;
            }
            else
            {
                date |= letter is 'd' or 'y';
                time |= letter is 'h' or 's';
            }
        }

        return (date, time);
    }

    private static int Index(string? text) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : -1;

    private sealed record RawRow(int Number, List<RawCell> Cells);

    private sealed record RawCell(int Column, string Type, int Style, string Value)
    {
        public bool IsShared => Type == "s";
    }
}
