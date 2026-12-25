using System.Text;
using Stifinder.Preview.Content;

namespace Stifinder.Preview.Readers;

internal static class CsvReader
{
    public const int MostRows = 1000;
    public const int MostColumns = 40;
    private const int LongestCell = 500;

    /// <summary>In the order they win when several fit: Danish files use ";" because "," is the decimal sign.</summary>
    private static readonly char[] Separators = [';', '\t', '|', ','];

    /// <param name="text">The start of the file, or all of it.</param>
    /// <param name="isCut">True when the file goes on after the text, so the last line can be half a line.</param>
    public static TableSheet Read(string text, bool isCut)
    {
        char? given = null;
        if (text.StartsWith("sep=", StringComparison.OrdinalIgnoreCase) && text.Length > 4)
        {
            given = text[4];
            var end = text.IndexOf('\n', StringComparison.Ordinal);
            text = end < 0 ? "" : text[(end + 1)..];
        }

        if (isCut)
        {
            var lastBreak = text.LastIndexOf('\n');
            text = lastBreak < 0 ? text : text[..lastBreak];
        }

        var (rows, hasMore) = Parse(text, given ?? FindSeparator(text), MostRows + 1);
        var width = rows.Count == 0 ? 0 : rows.Max(row => row.Count);
        var hasHeading = rows.Count > 1 && rows[0].All(cell => cell.Length > 0 && !NumberText.IsNumber(cell));
        IReadOnlyList<string> header = hasHeading
            ? [.. rows[0], .. Enumerable.Range(rows[0].Count, width - rows[0].Count).Select(ColumnNames.Of)]
            : [.. Enumerable.Range(0, width).Select(ColumnNames.Of)];
        var body = rows.Skip(hasHeading ? 1 : 0).Take(MostRows).ToList();
        return new TableSheet("", header, body, HasPositions: false, isCut || hasMore || body.Count + (hasHeading ? 1 : 0) < rows.Count);
    }

    private static char FindSeparator(string text)
    {
        var best = ',';
        var bestShare = 0.0;
        foreach (var separator in Separators)
        {
            var (rows, _) = Parse(text, separator, 20);
            if (rows.Count == 0 || rows[0].Count < 2)
            {
                continue;
            }

            var share = rows.Count(row => row.Count == rows[0].Count) / (double)rows.Count;
            if (share > bestShare + 0.05)
            {
                (best, bestShare) = (separator, share);
            }
        }

        return best;
    }

    private static (List<IReadOnlyList<string>> Rows, bool HasMore) Parse(string text, char separator, int mostRows)
    {
        var rows = new List<IReadOnlyList<string>>();
        var row = new List<string>();
        var cell = new StringBuilder();
        var inQuotes = false;
        var isCut = false;
        for (var i = 0; i < text.Length; i++)
        {
            var letter = text[i];
            if (inQuotes)
            {
                if (letter != '"')
                {
                    Append(letter);
                }
                else if (i + 1 < text.Length && text[i + 1] == '"')
                {
                    Append('"');
                    i++;
                }
                else
                {
                    inQuotes = false;
                }
            }
            else if (letter == '"' && cell.Length == 0)
            {
                inQuotes = true;
            }
            else if (letter == separator)
            {
                EndCell();
            }
            else if (letter is '\n' or '\r')
            {
                if (letter == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                {
                    i++;
                }

                EndRow();
                if (rows.Count == mostRows)
                {
                    return (rows, isCut || i + 1 < text.Length);
                }
            }
            else
            {
                Append(letter);
            }
        }

        EndRow();
        return (rows, isCut);

        void Append(char letter)
        {
            if (cell.Length >= LongestCell)
            {
                return;
            }

            if (letter is '\n' or '\r' or '\t')
            {
                if (cell.Length > 0 && cell[^1] != ' ')
                {
                    cell.Append(' ');
                }

                return;
            }

            cell.Append(letter);
        }

        void EndCell()
        {
            if (row.Count < MostColumns)
            {
                row.Add(cell.ToString().Trim());
            }
            else
            {
                isCut = true;
            }

            cell.Clear();
        }

        void EndRow()
        {
            if (cell.Length > 0 || row.Count > 0)
            {
                EndCell();
                rows.Add(row);
                row = [];
            }

            inQuotes = false;
        }
    }
}
