using System.Globalization;
using System.Text;

namespace Stifinder.Preview.Tests;

/// <summary>PDF files written by hand to trouble the program that draws them. They can do nothing else.</summary>
internal static class HostilePdf
{
    /// <summary>Two forms that draw each other, 700 bytes in all. Windows never finishes the page.</summary>
    public static string Endless(string path)
    {
        const string form = "<< /Type /XObject /Subtype /Form /BBox [0 0 10 10] /Resources << /XObject << /F 5 0 R /G 6 0 R >> >> /Length 11 >>\nstream\n";
        return Write(
            path,
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 600 800] /Contents 4 0 R /Resources << /XObject << /F 5 0 R >> >> >>",
            "<<  /Length 5 >>\nstream\n/F Do\nendstream",
            form + "/G Do /G Do\nendstream",
            form + "/F Do /F Do\nendstream");
    }

    /// <summary>One page with a square on it, and a size that is up to the caller.</summary>
    public static string OfSize(string path, string box) => Write(
        path,
        "<< /Type /Catalog /Pages 2 0 R >>",
        "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
        $"<< /Type /Page /Parent 2 0 R /MediaBox [{box}] /Contents 4 0 R /Resources << >> >>",
        "<< /Length 28 >>\nstream\n0.2 0.3 0.8 rg 0 0 50 50 re f\nendstream");

    private static string Write(string path, params string[] objects)
    {
        var pdf = new StringBuilder("%PDF-1.4\n");
        var offsets = new List<int>();
        for (var i = 0; i < objects.Length; i++)
        {
            offsets.Add(pdf.Length);
            pdf.Append(CultureInfo.InvariantCulture, $"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }

        var table = pdf.Length;
        pdf.Append(CultureInfo.InvariantCulture, $"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
        offsets.ForEach(offset => pdf.Append(CultureInfo.InvariantCulture, $"{offset:D10} 00000 n \n"));
        pdf.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{table}\n%%EOF\n");
        File.WriteAllText(path, pdf.ToString(), Encoding.ASCII);
        return path;
    }
}
