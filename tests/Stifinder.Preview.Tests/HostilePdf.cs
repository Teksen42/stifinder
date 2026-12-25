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

    /// <summary>
    /// An ordinary page that asks for a password. What the password is nobody knows, and nothing in it is really encrypted:
    /// whoever opens it tries an empty one first, and finds that it is not that.
    /// </summary>
    /// <param name="version">3 and 4 are the old ways, 6 is the one of today, and 0 is a lock Windows has never heard of.</param>
    public static string WithPassword(string path, int version)
    {
        var noise = new Random(version);
        string Noise(int length) => "<" + string.Concat(Enumerable.Range(0, length).Select(_ => noise.Next(256).ToString("X2", CultureInfo.InvariantCulture))) + ">";
        var shared = $"/Filter /Standard /P -44 /R {version} /O {Noise(version == 6 ? 48 : 32)} /U {Noise(version == 6 ? 48 : 32)}";
        var filters = (string method, int length) => $"/CF << /StdCF << /CFM /{method} /AuthEvent /DocOpen /Length {length} >> >> /StmF /StdCF /StrF /StdCF";
        var encryption = version switch
        {
            3 => $"<< {shared} /V 2 /Length 128 >>",
            4 => $"<< {shared} /V 4 /Length 128 {filters("AESV2", 16)} >>",
            6 => $"<< {shared} /V 5 /Length 256 {filters("AESV3", 32)} /OE {Noise(32)} /UE {Noise(32)} /Perms {Noise(16)} >>",
            _ => "<< /Filter /Novafikt.Lock /V 1 >>",
        };
        return WriteWith(path, $"/Encrypt 5 0 R /ID [{Noise(16)} {Noise(16)}]",
        [
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 600 800] /Contents 4 0 R /Resources << >> >>",
            "<< /Length 28 >>\nstream\n0.2 0.3 0.8 rg 0 0 50 50 re f\nendstream",
            encryption,
        ]);
    }

    private static string Write(string path, params string[] objects) => WriteWith(path, "", objects);

    private static string WriteWith(string path, string trailer, string[] objects)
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
        pdf.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R {trailer} >>\nstartxref\n{table}\n%%EOF\n");
        File.WriteAllText(path, pdf.ToString(), Encoding.ASCII);
        return path;
    }
}
