using Stifinder.Core.Model;

namespace Stifinder.Core.Search;

/// <summary>
/// What a word says about the kind of file. A filter leaves other files out; the extensions in
/// <see cref="Hint"/> only count in favour, for words that may as well be part of a name.
/// </summary>
internal sealed record KindWord(FileKind? Kind = null, string[]? Extensions = null, bool KeepWord = false, string[]? Hint = null);

internal static class KindWords
{
    /// <summary>Words that only say "file" after a kind: "java-filer", "pdf fil", "excel ark".</summary>
    private static readonly HashSet<string> FileWords =
        Set("fil filer filen filerne filens file files ark arket dokument dokumenter dokumentet dokumenterne document documents format formatet");

    private static readonly HashSet<string> CodeWords = Set("kode koden kodefil kodefiler kildekode script scripts class classes klasse klasser source");

    private static readonly HashSet<string> Documents = Set("dokument dokumenter dokumentet dokumenterne document documents");

    private static readonly Dictionary<string, KindWord> Words = Build();

    /// <summary>Programming languages by what people call them. "java" may also be part of a name, so alone it is a hint.</summary>
    private static readonly Dictionary<string, string[]> Languages = new(StringComparer.Ordinal)
    {
        ["java"] = ["java"],
        ["kotlin"] = ["kt", "kts"],
        ["c#"] = ["cs"],
        ["csharp"] = ["cs"],
        ["c++"] = ["cpp", "hpp", "h"],
        ["cpp"] = ["cpp", "hpp", "h"],
        ["c"] = ["c", "h"],
        ["python"] = ["py", "ipynb"],
        ["javascript"] = ["js", "jsx", "mjs", "cjs"],
        ["js"] = ["js", "jsx", "mjs", "cjs"],
        ["typescript"] = ["ts", "tsx"],
        ["ts"] = ["ts", "tsx"],
        ["html"] = ["html", "htm"],
        ["css"] = ["css", "scss"],
        ["sql"] = ["sql"],
        ["json"] = ["json"],
        ["xml"] = ["xml"],
        ["yaml"] = ["yml", "yaml"],
        ["php"] = ["php"],
        ["ruby"] = ["rb"],
        ["rust"] = ["rs"],
        ["go"] = ["go"],
        ["swift"] = ["swift"],
        ["dart"] = ["dart"],
        ["powershell"] = ["ps1"],
        ["bash"] = ["sh"],
        ["markdown"] = ["md", "markdown"],
        ["latex"] = ["tex"],
    };

    private static readonly HashSet<string> Projects = Set("projekt projektet project projects repo repoet repository app appen applikation applikationen application kodebase codebase");

    /// <summary>True for a word that says that something is a project, when its name is next to it.</summary>
    public static bool IsProjectWord(string word) => Projects.Contains(word);

    public static bool IsFileWord(string word) => FileWords.Contains(word);

    public static bool IsCodeWord(string word) => FileWords.Contains(word) || CodeWords.Contains(word);

    public static bool IsDocumentWord(string word) => Documents.Contains(word);

    /// <summary>The last half of a compound that says nothing: "skattepapirer" are papers on tax, and "spejderting" is anything on scouting.</summary>
    public static bool IsPaperWord(string word) => word is "papir" or "dokument" or "fil" or "filer" or "ting" or "sag" or "sager";

    public static string[]? Language(string word) => Languages.GetValueOrDefault(word);

    public static KindWord? Find(string word)
    {
        if (Words.TryGetValue(word, out var found))
        {
            return found;
        }

        // "pdferne", "videoerne", "skaermbilledet"
        foreach (var ending in (string[])["erne", "ene", "er", "en", "et", "ne", "n", "r", "s", "t"])
        {
            if (word.Length > ending.Length + 2 && word.EndsWith(ending, StringComparison.Ordinal) && Words.TryGetValue(word[..^ending.Length], out found))
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>The extension and the ones that mean the same: "jpg" is also "jpeg".</summary>
    public static string[] Siblings(string extension) => extension switch
    {
        "jpg" or "jpeg" => ["jpg", "jpeg"],
        "tif" or "tiff" => ["tif", "tiff"],
        "htm" or "html" => ["htm", "html"],
        "yml" or "yaml" => ["yml", "yaml"],
        _ => [extension],
    };

    private static Dictionary<string, KindWord> Build()
    {
        var words = new Dictionary<string, KindWord>(StringComparer.Ordinal);
        Add(new(FileKind.Pdf), "pdf pdffil");
        Add(new(Extensions: ["doc", "docx", "docm", "dotx"]), "word worddokument wordfil doc");
        Add(new(FileKind.Spreadsheet), "excel excelark excelfil regneark regnearksfil spreadsheet");
        Add(new(FileKind.Presentation), "powerpoint powerpointfil powerpointpraesentation");
        Add(new(FileKind.Image), "billede billedfil foto fotografi fotografier image picture photo");
        Add(new(FileKind.Image, KeepWord: true), "skaermbillede screenshot skaermklip skaermdump skaermprint");
        Add(new(FileKind.Video), "video videofil videoklip");
        Add(new(FileKind.Audio), "lyd lydfil lydoptagelse audio");
        Add(new(FileKind.Archive), "zip zipfil zipmappe zippede zippet rar");
        Add(new(FileKind.Installer), "installationsfil installationsprogram installer");
        Add(new(FileKind.Text), "tekstfil");
        Add(new(FileKind.Code), "kildekode kodefil");
        Add(new(FileKind.Folder), "mappe mapper folder directory");
        foreach (var extension in "docx doc xlsx xls pptx ppt jpg jpeg png gif svg webp heic mp3 mp4 m4a wav mov mkv csv txt rtf odt exe msi iso ics eml epub drawio psd".Split(' '))
        {
            words.TryAdd(extension, new(Extensions: Siblings(extension)));
        }

        return words;

        void Add(KindWord kind, string list)
        {
            foreach (var word in list.Split(' '))
            {
                words.Add(word, kind);
            }
        }
    }

    private static HashSet<string> Set(string words) => new(words.Split(' '), StringComparer.Ordinal);
}
