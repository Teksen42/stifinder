using System.Globalization;
using System.Text;
using Stifinder.Core.Indexing;
using Stifinder.Core.Text;

namespace Stifinder.Core.Tidy;

/// <summary>Which folder names can be used, and which names mean the same folder.</summary>
internal static class FolderNames
{
    private const int MaxLength = 40;
    private static readonly char[] Separators = ['/', '\\'];
    private static readonly char[] Braces = ['{', '}'];
    private static readonly char[] Invalid = Path.GetInvalidFileNameChars();
    private static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$",
        "COM0", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "COM¹", "COM²", "COM³",
        "LPT0", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9", "LPT¹", "LPT²", "LPT³",
    };

    /// <summary>Names people and programs use for the same folder. "Arkiv" is not here: it means old things, not zip files.</summary>
    private static readonly Dictionary<string, int> Synonyms = BuildSynonyms(
        ["Skærmbilleder", "Screenshots", "Skærmdumps", "Skærmklip", "Screen shots"],
        ["Billeder", "Fotos", "Foto", "Pictures", "Images", "Photos", "Pics"],
        ["Dokumenter", "Documents", "Docs"],
        ["Regneark", "Spreadsheets", "Excel", "Excel-ark"],
        ["Præsentationer", "Presentations", "PowerPoint", "Slides"],
        ["Videoer", "Videos", "Film", "Movies"],
        ["Lyd", "Lydfiler", "Audio", "Musik", "Music"],
        ["Zip-filer", "Zip", "Zip files"],
        ["Programmer", "Programs", "Installationsfiler", "Installers", "Software", "Apps"],
        ["Kode", "Code", "Kildekode", "Scripts"]);

    /// <summary>
    /// Makes a usable name out of one from outside, or null when it cannot be trusted. "Studie/P3" becomes "Studie",
    /// because there is one level only; anything that tries to go up or to another drive is dropped.
    /// </summary>
    public static string? Clean(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw) || raw.Length > 200 || CprMasker.IsIn(raw))
        {
            return null;
        }

        var parts = raw.Split(Separators);
        if (parts[0].Trim().Length == 0 || parts.Any(part => part.Trim() == "..") || (parts.Length > 1 && parts[0].Contains(':', StringComparison.Ordinal)))
        {
            return null;
        }

        var name = new StringBuilder();
        foreach (var c in parts[0].Normalize(NormalizationForm.FormC))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) is UnicodeCategory.Format or UnicodeCategory.Control || (Array.IndexOf(Invalid, c) >= 0))
            {
                continue;
            }

            if (char.IsWhiteSpace(c) && (name.Length == 0 || name[^1] == ' '))
            {
                continue;
            }

            name.Append(char.IsWhiteSpace(c) ? ' ' : c);
        }

        var clean = Shorten(name.ToString().Trim(' ', '.')).TrimEnd(' ', '.', ',', '-');
        return clean.Any(char.IsLetterOrDigit) && clean[0] != '$' && IsUsable(clean) ? clean : null;
    }

    /// <summary>
    /// One plain name that Windows keeps as it is written. A name with a class in braces, such as "R.{645FF040-...}", is
    /// shown as something else, and the files in the folder cannot be seen. So no braces at all.
    /// </summary>
    public static bool IsUsable(string? name) =>
        !string.IsNullOrWhiteSpace(name) &&
        name.Length <= 255 &&
        name.IndexOfAny(Invalid) < 0 &&
        name.IndexOfAny(Braces) < 0 &&
        !HasBrokenCharacter(name) &&
        name[^1] is not ('.' or ' ') &&
        name[0] != ' ' &&
        !Reserved.Contains(name.Split('.')[0].TrimEnd());

    /// <summary>
    /// True when there is half an emoji in the name. Windows allows it, but no text file can hold it, so the journal would
    /// write another name down and the undo would never find the file.
    /// </summary>
    public static bool HasBrokenCharacter(string name)
    {
        for (var i = 0; i < name.Length; i++)
        {
            if (char.IsSurrogate(name[i]) && !char.IsSurrogatePair(name, i++))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The folder that is there already under this name or one that means the same.</summary>
    public static string? FindExisting(string name, IEnumerable<string> existing)
    {
        string? similar = null;
        foreach (var folder in existing)
        {
            if (string.Equals(folder, name, StringComparison.OrdinalIgnoreCase))
            {
                return folder;
            }

            if (similar is null && MeansTheSame(folder, name))
            {
                similar = folder;
            }
        }

        return similar;
    }

    public static bool MeansTheSame(string one, string other)
    {
        var (first, second) = (Key(one), Key(other));
        return first.Length > 0 &&
            (first == second || (Synonyms.TryGetValue(first, out var group) && Synonyms.TryGetValue(second, out var same) && group == same));
    }

    /// <summary>A path in the folder that nothing uses: "navn.pdf", then "navn (2).pdf", "navn (3).pdf" and so on.</summary>
    public static string FreePath(string folder, string fileName)
    {
        var path = Path.Combine(folder, fileName);
        var extension = Path.GetExtension(fileName);
        var name = Path.GetFileNameWithoutExtension(fileName);
        for (var number = 2; Path.Exists(path); number++)
        {
            var ending = string.Create(CultureInfo.InvariantCulture, $" ({number}){extension}");
            var room = Math.Max(1, 255 - ending.Length);
            path = Path.Combine(folder, Cut(name, room) + ending);
        }

        return path;
    }

    /// <summary>The word without its most common endings, so "Billede", "Billeder" and "Billederne" are equal.</summary>
    public static string Stem(string word)
    {
        foreach (var ending in (ReadOnlySpan<string>)["erne", "ene", "er", "en", "et", "es", "e", "s"])
        {
            if (word.Length - ending.Length >= 3 && word.EndsWith(ending, StringComparison.Ordinal))
            {
                var stem = word[..^ending.Length];
                return stem.Length > 3 && stem[^1] == stem[^2] ? stem[..^1] : stem; // programm(er) -> program
            }
        }

        return word;
    }

    private static string Key(string name) => string.Concat(TextNormalizer.Words(name).Select(Stem));

    private static string Shorten(string name)
    {
        if (name.Length <= MaxLength)
        {
            return name;
        }

        var space = name.LastIndexOf(' ', MaxLength);
        return space > MaxLength / 2 ? name[..space] : Cut(name, MaxLength);
    }

    /// <summary>An emoji takes two places, and half of one is not a name Windows and the journal agree on.</summary>
    private static string Cut(string name, int length) =>
        name.Length <= length ? name : name[..(char.IsHighSurrogate(name[length - 1]) ? length - 1 : length)];

    private static Dictionary<string, int> BuildSynonyms(params string[][] groups)
    {
        var map = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < groups.Length; i++)
        {
            foreach (var name in groups[i])
            {
                map[Key(name)] = i;
            }
        }

        return map;
    }
}
