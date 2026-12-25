using System.Globalization;
using Stifinder.Core.Model;

namespace Stifinder.Preview.Content;

/// <summary>Sizes, times and names of file types, the way they are written on screen.</summary>
internal static class DanishText
{
    private static readonly CultureInfo Danish = CultureInfo.GetCultureInfo("da-DK");

    private static readonly Dictionary<string, string> Types = new(StringComparer.Ordinal)
    {
        ["docx"] = "Word-dokument",
        ["docm"] = "Word-dokument",
        ["dotx"] = "Word-skabelon",
        ["doc"] = "Word-dokument",
        ["odt"] = "OpenDocument-tekst",
        ["rtf"] = "RTF-dokument",
        ["tex"] = "LaTeX-dokument",
        ["epub"] = "E-bog",
        ["xlsx"] = "Excel-regneark",
        ["xlsm"] = "Excel-regneark",
        ["xltx"] = "Excel-skabelon",
        ["xls"] = "Excel-regneark",
        ["csv"] = "CSV-fil",
        ["tsv"] = "TSV-fil",
        ["pptx"] = "PowerPoint-præsentation",
        ["pptm"] = "PowerPoint-præsentation",
        ["potx"] = "PowerPoint-skabelon",
        ["ppt"] = "PowerPoint-præsentation",
        ["pdf"] = "PDF",
        ["txt"] = "Tekstfil",
        ["log"] = "Logfil",
        ["md"] = "Markdown",
        ["markdown"] = "Markdown",
        ["eml"] = "E-mail",
        ["msg"] = "E-mail",
        ["ics"] = "Kalenderaftale",
        ["jpg"] = "JPEG-billede",
        ["jpeg"] = "JPEG-billede",
        ["tif"] = "TIFF-billede",
        ["ico"] = "Ikon",
        ["drawio"] = "Draw.io-diagram",
        ["cs"] = "C#-kode",
        ["js"] = "JavaScript",
        ["mjs"] = "JavaScript",
        ["cjs"] = "JavaScript",
        ["jsx"] = "React-kode",
        ["tsx"] = "React-kode",
        ["ts"] = "TypeScript",
        ["py"] = "Python-kode",
        ["java"] = "Java-kode",
        ["kt"] = "Kotlin-kode",
        ["cpp"] = "C++-kode",
        ["hpp"] = "C++-kode",
        ["rs"] = "Rust-kode",
        ["go"] = "Go-kode",
        ["ps1"] = "PowerShell-script",
        ["sh"] = "Shell-script",
        ["bat"] = "Batchfil",
        ["cmd"] = "Batchfil",
        ["html"] = "Webside",
        ["htm"] = "Webside",
        ["ipynb"] = "Jupyter-notesbog",
        ["zip"] = "Zip-fil",
        ["exe"] = "Program",
        ["msi"] = "Installationsfil",
        ["lnk"] = "Genvej",
        ["url"] = "Genvej til internettet",
        ["ttf"] = "Skrifttype",
        ["otf"] = "Skrifttype",
    };

    public static string Size(long bytes)
    {
        if (bytes < 1024)
        {
            return bytes.ToString("N0", Danish) + " byte";
        }

        var value = bytes / 1024.0;
        string[] units = ["KB", "MB", "GB", "TB"];
        var unit = 0;
        while (value >= 1023.5 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        return value.ToString(value < 100 ? "#,0.#" : "N0", Danish) + " " + units[unit];
    }

    /// <summary>Short when it is recent: "i dag kl. 09.05". The year is only there when it is another one.</summary>
    public static string Time(DateTime time, DateTime now)
    {
        // Windows gives the year 1601 when it does not know.
        if (time.Year < 1970)
        {
            return "ukendt";
        }

        var clock = " kl. " + time.ToString("HH\\.mm", Danish);
        return (now.Date - time.Date).Days switch
        {
            0 => "i dag" + clock,
            1 => "i går" + clock,
            _ when time.Year == now.Year => time.ToString("d. MMMM", Danish) + clock,
            _ => time.ToString("d. MMMM yyyy", Danish),
        };
    }

    public static string Duration(TimeSpan duration)
    {
        var seconds = TimeSpan.FromSeconds(Math.Round(duration.TotalSeconds));
        return seconds.TotalHours >= 1
            ? $"{(int)seconds.TotalHours}:{seconds.Minutes:D2}:{seconds.Seconds:D2}"
            : $"{seconds.Minutes}:{seconds.Seconds:D2}";
    }

    public static string Number(long number) => number.ToString("N0", Danish);

    public static string Count(long number, string one, string many) => Number(number) + " " + (number == 1 ? one : many);

    public static string Type(string extension, FileKind kind)
    {
        if (kind == FileKind.Folder)
        {
            return "Mappe";
        }

        if (Types.TryGetValue(extension, out var name))
        {
            return name;
        }

        if (extension.Length is 0 or > 12)
        {
            return "Fil";
        }

        return extension.ToUpperInvariant() + kind switch
        {
            FileKind.Image => "-billede",
            FileKind.Video => "-video",
            FileKind.Audio => "-lyd",
            FileKind.Archive => "-arkiv",
            FileKind.Code => "-kode",
            _ => "-fil",
        };
    }
}
