using System.Globalization;
using System.Text;

namespace Stifinder.Fixtures;

/// <summary>PDF files written by hand, so each oddity is there on purpose.</summary>
public static class PdfFiles
{
    /// <summary>One page with a line for each text, every line placed on its own.</summary>
    public static void Lines(string path, params string[] lines) => FromContent(path, LinesContent(lines));

    public static string LinesContent(params string[] lines) =>
        $"BT /F1 12 Tf 60 760 Td {string.Join(" 0 -18 Td ", lines.Select(line => $"({Escape(line)}) Tj"))} ET";

    /// <summary>One page for each content stream.</summary>
    public static void FromContent(string path, params string[] contents)
    {
        var pdf = new Builder();
        var kids = string.Join(' ', Enumerable.Range(0, contents.Length).Select(i => $"{4 + (i * 2)} 0 R"));
        pdf.Add("<< /Type /Catalog /Pages 2 0 R >>");
        pdf.Add($"<< /Type /Pages /Kids [{kids}] /Count {contents.Length} >>");
        pdf.Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>");
        for (var i = 0; i < contents.Length; i++)
        {
            pdf.Add($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 3 0 R >> >> /Contents {5 + (i * 2)} 0 R >>");
            pdf.Add($"<< /Length {contents[i].Length} >>\nstream\n{contents[i]}\nendstream");
        }

        File.WriteAllBytes(path, pdf.Finish());
    }

    public static void EmptyPages(string path, int count)
    {
        var pdf = new Builder();
        pdf.Add("<< /Type /Catalog /Pages 2 0 R >>");
        pdf.Add($"<< /Type /Pages /Kids [{string.Join(' ', Enumerable.Range(3, count).Select(id => $"{id} 0 R"))}] /Count {count} >>");
        for (var i = 0; i < count; i++)
        {
            pdf.Add("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << >> >>");
        }

        File.WriteAllBytes(path, pdf.Finish());
    }

    /// <summary>The first half of a good file, like a download that stopped.</summary>
    public static void CutOff(string path)
    {
        Lines(path, "Denne fil er aldrig blevet hentet helt ned.", "Resten mangler.");
        var all = File.ReadAllBytes(path);
        File.WriteAllBytes(path, all[..(all.Length / 2)]);
    }

    /// <summary>The list of pages contains itself through another list.</summary>
    public static void PagesInACircle(string path)
    {
        var pdf = new Builder();
        pdf.Add("<< /Type /Catalog /Pages 2 0 R >>");
        pdf.Add("<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        pdf.Add("<< /Type /Pages /Parent 2 0 R /Kids [2 0 R] /Count 1 >>");
        File.WriteAllBytes(path, pdf.Finish());
    }

    /// <summary>The table of objects says that the one before it is itself.</summary>
    public static void TableInACircle(string path)
    {
        var pdf = new Builder();
        pdf.Add("<< /Type /Catalog /Pages 2 0 R >>");
        pdf.Add("<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        pdf.Add("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << >> >>");
        File.WriteAllBytes(path, pdf.Finish(table => $"/Prev {table}"));
    }

    /// <summary>A form that draws itself.</summary>
    public static void FormInACircle(string path)
    {
        const string Content = "/X1 Do";
        var pdf = new Builder();
        pdf.Add("<< /Type /Catalog /Pages 2 0 R >>");
        pdf.Add("<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        pdf.Add("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /XObject << /X1 4 0 R >> >> /Contents 5 0 R >>");
        pdf.Add($"<< /Type /XObject /Subtype /Form /BBox [0 0 595 842] /Resources << /XObject << /X1 4 0 R >> >> /Length {Content.Length} >>\nstream\n{Content}\nendstream");
        pdf.Add($"<< /Length {Content.Length} >>\nstream\n{Content}\nendstream");
        File.WriteAllBytes(path, pdf.Finish());
    }

    /// <summary>Locked with a password nobody has.</summary>
    public static void Encrypted(string path)
    {
        var random = new Random(4);
        var pdf = new Builder();
        pdf.Add("<< /Type /Catalog /Pages 2 0 R >>");
        pdf.Add("<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        pdf.Add("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << >> >>");
        pdf.Add($"<< /Filter /Standard /V 2 /R 3 /Length 128 /P -3904 /O <{Hex(32)}> /U <{Hex(32)}> >>");
        File.WriteAllBytes(path, pdf.Finish(_ => $"/Encrypt 4 0 R /ID [<{Hex(16)}> <{Hex(16)}>]"));

        string Hex(int length)
        {
            var bytes = new byte[length];
            random.NextBytes(bytes);
            return Convert.ToHexString(bytes);
        }
    }

    /// <summary>Lists inside lists. A reader that calls itself for each one runs out of stack, which ends the whole program.</summary>
    public static void DeepLists(string path, int depth)
    {
        var pdf = new Builder();
        pdf.Add($"<< /Type /Catalog /Pages 2 0 R /Extra {new string('[', depth)}{new string(']', depth)} >>");
        pdf.Add("<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        pdf.Add("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << >> >>");
        File.WriteAllBytes(path, pdf.Finish());
    }

    /// <summary>For a string in a content stream. Letters outside ASCII are written as in WinAnsiEncoding.</summary>
    public static string Escape(string text)
    {
        var result = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            var code = c switch
            {
                '\u2013' => 0x96,
                '\u2014' => 0x97,
                < (char)256 => c,
                _ => throw new ArgumentException($"U+{(int)c:X4} is not in WinAnsiEncoding.", nameof(text)),
            };
            if (code is '(' or ')' or '\\')
            {
                result.Append('\\').Append((char)code);
            }
            else if (code < 128)
            {
                result.Append((char)code);
            }
            else
            {
                result.Append('\\').Append(Convert.ToString(code, 8).PadLeft(3, '0'));
            }
        }

        return result.ToString();
    }

    private sealed class Builder
    {
        private readonly StringBuilder _text = new("%PDF-1.4\n");
        private readonly List<int> _offsets = [];

        public void Add(string body)
        {
            _offsets.Add(_text.Length);
            _text.Append(CultureInfo.InvariantCulture, $"{_offsets.Count} 0 obj\n{body}\nendobj\n");
        }

        /// <param name="extra">More for the trailer; gets the place of the table of objects.</param>
        public byte[] Finish(Func<int, string>? extra = null)
        {
            var table = _text.Length;
            _text.Append(CultureInfo.InvariantCulture, $"xref\n0 {_offsets.Count + 1}\n0000000000 65535 f \n");
            foreach (var offset in _offsets)
            {
                _text.Append(CultureInfo.InvariantCulture, $"{offset:D10} 00000 n \n");
            }

            _text.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {_offsets.Count + 1} /Root 1 0 R {extra?.Invoke(table)} >>\nstartxref\n{table}\n%%EOF\n");
            return Encoding.Latin1.GetBytes(_text.ToString());
        }
    }
}
