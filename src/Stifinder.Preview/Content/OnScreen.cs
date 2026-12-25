using System.Globalization;
using Stifinder.Core.Model;
using static Stifinder.Core.Text.Speech;

namespace Stifinder.Preview.Content;

/// <summary>Sizes, times and names of file types, the way they are written on screen in the chosen language.</summary>
internal static class OnScreen
{
    private static readonly Dictionary<string, (string Danish, string English)> Types = new(StringComparer.Ordinal)
    {
        ["docx"] = ("Word-dokument", "Word document"),
        ["docm"] = ("Word-dokument", "Word document"),
        ["dotx"] = ("Word-skabelon", "Word template"),
        ["doc"] = ("Word-dokument", "Word document"),
        ["odt"] = ("OpenDocument-tekst", "OpenDocument text"),
        ["rtf"] = ("RTF-dokument", "RTF document"),
        ["tex"] = ("LaTeX-dokument", "LaTeX document"),
        ["epub"] = ("E-bog", "E-book"),
        ["xlsx"] = ("Excel-regneark", "Excel spreadsheet"),
        ["xlsm"] = ("Excel-regneark", "Excel spreadsheet"),
        ["xltx"] = ("Excel-skabelon", "Excel template"),
        ["xls"] = ("Excel-regneark", "Excel spreadsheet"),
        ["csv"] = ("CSV-fil", "CSV file"),
        ["tsv"] = ("TSV-fil", "TSV file"),
        ["pptx"] = ("PowerPoint-præsentation", "PowerPoint presentation"),
        ["pptm"] = ("PowerPoint-præsentation", "PowerPoint presentation"),
        ["potx"] = ("PowerPoint-skabelon", "PowerPoint template"),
        ["ppt"] = ("PowerPoint-præsentation", "PowerPoint presentation"),
        ["pdf"] = ("PDF", "PDF"),
        ["txt"] = ("Tekstfil", "Text file"),
        ["log"] = ("Logfil", "Log file"),
        ["md"] = ("Markdown", "Markdown"),
        ["markdown"] = ("Markdown", "Markdown"),
        ["eml"] = ("E-mail", "Email"),
        ["msg"] = ("E-mail", "Email"),
        ["ics"] = ("Kalenderaftale", "Calendar event"),
        ["jpg"] = ("JPEG-billede", "JPEG picture"),
        ["jpeg"] = ("JPEG-billede", "JPEG picture"),
        ["tif"] = ("TIFF-billede", "TIFF picture"),
        ["ico"] = ("Ikon", "Icon"),
        ["drawio"] = ("Draw.io-diagram", "Draw.io diagram"),
        ["cs"] = ("C#-kode", "C# code"),
        ["js"] = ("JavaScript", "JavaScript"),
        ["mjs"] = ("JavaScript", "JavaScript"),
        ["cjs"] = ("JavaScript", "JavaScript"),
        ["jsx"] = ("React-kode", "React code"),
        ["tsx"] = ("React-kode", "React code"),
        ["ts"] = ("TypeScript", "TypeScript"),
        ["py"] = ("Python-kode", "Python code"),
        ["java"] = ("Java-kode", "Java code"),
        ["kt"] = ("Kotlin-kode", "Kotlin code"),
        ["cpp"] = ("C++-kode", "C++ code"),
        ["hpp"] = ("C++-kode", "C++ code"),
        ["rs"] = ("Rust-kode", "Rust code"),
        ["go"] = ("Go-kode", "Go code"),
        ["ps1"] = ("PowerShell-script", "PowerShell script"),
        ["sh"] = ("Shell-script", "Shell script"),
        ["bat"] = ("Batchfil", "Batch file"),
        ["cmd"] = ("Batchfil", "Batch file"),
        ["html"] = ("Webside", "Web page"),
        ["htm"] = ("Webside", "Web page"),
        ["ipynb"] = ("Jupyter-notesbog", "Jupyter notebook"),
        ["zip"] = ("Zip-fil", "Zip file"),
        ["exe"] = ("Program", "Program"),
        ["msi"] = ("Installationsfil", "Installer"),
        ["lnk"] = ("Genvej", "Shortcut"),
        ["url"] = ("Genvej til internettet", "Internet shortcut"),
        ["ttf"] = ("Skrifttype", "Font"),
        ["otf"] = ("Skrifttype", "Font"),
    };

    public static string Size(long bytes)
    {
        if (bytes < 1024)
        {
            return bytes.ToString("N0", Culture) + Say(" byte", bytes == 1 ? " byte" : " bytes");
        }

        var value = bytes / 1024.0;
        string[] units = ["KB", "MB", "GB", "TB"];
        var unit = 0;
        while (value >= 1023.5 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        return value.ToString(value < 100 ? "#,0.#" : "N0", Culture) + " " + units[unit];
    }

    /// <summary>Short when it is recent: "i dag kl. 09.05". The year is only there when it is another one.</summary>
    public static string Time(DateTime time, DateTime now)
    {
        // Windows gives the year 1601 when it does not know.
        if (time.Year < 1970)
        {
            return Say("ukendt", "unknown");
        }

        var clock = Say(" kl. ", ", ") + time.ToString(Say("HH\\.mm", "HH:mm"), Culture);
        return (now.Date - time.Date).Days switch
        {
            0 => Say("i dag", "today") + clock,
            1 => Say("i går", "yesterday") + clock,
            _ when time.Year == now.Year => time.ToString(Say("d. MMMM", "d MMMM"), Culture) + clock,
            _ => time.ToString(Say("d. MMMM yyyy", "d MMMM yyyy"), Culture),
        };
    }

    public static string Duration(TimeSpan duration)
    {
        var seconds = TimeSpan.FromSeconds(Math.Round(duration.TotalSeconds));
        return seconds.TotalHours >= 1
            ? $"{(int)seconds.TotalHours}:{seconds.Minutes:D2}:{seconds.Seconds:D2}"
            : $"{seconds.Minutes}:{seconds.Seconds:D2}";
    }

    public static string Number(long number) => number.ToString("N0", Culture);

    public static string Count(long number, string one, string many) => Number(number) + " " + (number == 1 ? one : many);

    public static string Files(long number) => Count(number, Say("fil", "file"), Say("filer", "files"));

    public static string Type(string extension, FileKind kind)
    {
        if (kind == FileKind.Folder)
        {
            return Say("Mappe", "Folder");
        }

        if (Types.TryGetValue(extension, out var name))
        {
            return Say(name.Danish, name.English);
        }

        if (extension.Length is 0 or > 12)
        {
            return Say("Fil", "File");
        }

        return extension.ToUpperInvariant() + kind switch
        {
            FileKind.Image => Say("-billede", " picture"),
            FileKind.Video => Say("-video", " video"),
            FileKind.Audio => Say("-lyd", " audio"),
            FileKind.Archive => Say("-arkiv", " archive"),
            FileKind.Code => Say("-kode", " code"),
            _ => Say("-fil", " file"),
        };
    }
}
