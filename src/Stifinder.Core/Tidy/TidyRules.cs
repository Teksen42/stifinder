using System.Text.RegularExpressions;
using Stifinder.Core.Model;
using Stifinder.Core.Text;
using static Stifinder.Core.Text.Speech;

namespace Stifinder.Core.Tidy;

/// <summary>One file and the folder it should go to.</summary>
internal sealed record Placement(LooseFile File, string Folder, string Reason);

/// <summary>Sorting without Claude: by what the files share in their names, and otherwise by what they are.</summary>
internal static partial class TidyRules
{
    private const int FilesForTopic = 3;
    private const int MaxNewTopics = 6;
    private const int FilesWorthSorting = 4;

    /// <summary>Words that many unrelated files have in their names. In normalized form.</summary>
    private static readonly HashSet<string> Generic = WithStems(
        ("dokument document docs file files fil filer mappe folder pdf billede image images photo photos foto fotos picture pictures img dsc pic video movie audio " +
            "skaermbillede screenshot screen shot capture scan scanned scanning skan kopi copy copies final endelig faerdig finished version revision draft udkast kladde " +
            "rapport report note noter notes text tekst test temp untitled unavngivet navnloes ukendt unknown download downloads downloaded export eksport import output input " +
            "attachment vedhaeftet bilag side page pages part nummer number total liste list oversigt data info information readme rettet opdateret updated ny nyt nye new " +
            "gammel gamle old original edited redigeret klar skabelon template eksempel example whatsapp messenger facebook instagram snapchat chatgpt gemini google microsoft " +
            "windows android iphone samsung setup install installer update portable release build latest").Split(' '));

    /// <summary>Small words and times in Danish and English. In normalized form.</summary>
    private static readonly HashSet<string> Small =
    [
        .. ("alle alt anden andet andre at af and all are as but by can de dem den denne der deres det dette dig din dine dit du efter eller en end er et every for for foer " +
            "foerste fra from first second third last sidste naeste next have har hvad hvem hvor hvordan hvorfor how what when where which who why ikke not ind into its jeg kan " +
            "med min mine mit more most much mere mest meget nu og om op or our over paa sig sin skal some som than that the their them then there these this til to ud uden " +
            "under up var ved vi with without your you " +
            "mandag tirsdag onsdag torsdag fredag loerdag soendag monday tuesday wednesday thursday friday saturday sunday " +
            "januar februar marts april maj juni juli august september oktober november december january february march may june july october " +
            "jan feb mar apr jun jul aug sep sept okt oct nov dec uge week dag day dage days maaned month aar year dato date time kl").Split(' '),
    ];

    /// <param name="existing">Folders that can be used as they are, whatever they hold.</param>
    /// <param name="total">All files that may move, also those Claude has sorted. A handful of files does not need new folders.</param>
    public static IReadOnlyList<Placement> Sort(IReadOnlyList<LooseFile> files, IReadOnlyList<string> existing, string rootName, int total)
    {
        var words = files.ToDictionary(file => file, NameWords);
        var placed = new List<Placement>();
        var left = new List<LooseFile>();
        var topics = existing
            .Select(folder => (Folder: folder, Words: Tokens(folder).Select(Normal).Where(word => !IsEmptyWord(word)).Select(FolderNames.Stem).ToHashSet(StringComparer.Ordinal)))
            .Where(topic => topic.Words.Count > 0 && Categories.All(category => !FolderNames.MeansTheSame(category, topic.Folder)))
            .OrderByDescending(topic => topic.Words.Count)
            .ToList();
        foreach (var file in files)
        {
            var topic = HasTopic(file) ? topics.FirstOrDefault(topic => topic.Words.All(words[file].ContainsKey)).Folder : null;
            if (topic is null)
            {
                left.Add(file);
            }
            else
            {
                placed.Add(new Placement(file, topic, Say($"Navnet nævner {topic}", $"The name mentions {topic}")));
            }
        }

        var canMakeFolders = total >= FilesWorthSorting;
        if (canMakeFolders)
        {
            foreach (var (folder, members) in NewTopics(left, words, total, rootName))
            {
                var name = FolderNames.FindExisting(folder, existing) ?? folder;
                placed.AddRange(members.Select(file => new Placement(file, name, Say($"Navnet nævner {folder}", $"The name mentions {folder}"))));
                left.RemoveAll(members.Contains);
            }
        }

        foreach (var group in left.GroupBy(Category))
        {
            if (group.Key is null || FolderNames.MeansTheSame(group.Key, rootName))
            {
                continue;
            }

            var folder = FolderNames.FindExisting(group.Key, existing);
            if (folder is not null || (canMakeFolders && group.Count() > 1))
            {
                placed.AddRange(group.Select(file => new Placement(file, folder ?? group.Key, IsScreenshot(file) ? Say("Skærmbillede", "Screenshot") : FileKinds.NameOf(file.Kind))));
            }
        }

        return placed;
    }

    /// <summary>True for a program that is there to be run once. A program without an installer's name may be the program itself.</summary>
    public static bool IsInstaller(LooseFile file) =>
        file.Kind == FileKind.Installer &&
        (!file.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || IsInstallerName(file.Name));

    /// <summary>For .exe files, which can just as well be the program itself.</summary>
    public static bool IsInstallerName(string name) => InstallerName().IsMatch(name);

    /// <summary>Only to compare with, and <see cref="FolderNames.MeansTheSame"/> knows the English names too.</summary>
    private static readonly string[] Categories =
        [Say("Skærmbilleder", "Screenshots"), Say("Billeder", "Pictures"), Say("Dokumenter", "Documents"), Say("Regneark", "Spreadsheets"), Say("Præsentationer", "Presentations"), Say("Videoer", "Videos"), Say("Lyd", "Audio"), Say("Zip-filer", "Zip files"), Say("Programmer", "Programs"), Say("Kode", "Code")];

    private static string? Category(LooseFile file) => file.Kind switch
    {
        FileKind.Image => IsScreenshot(file) ? Say("Skærmbilleder", "Screenshots") : Say("Billeder", "Pictures"),
        FileKind.Pdf or FileKind.Document or FileKind.Text => Say("Dokumenter", "Documents"),
        FileKind.Spreadsheet => Say("Regneark", "Spreadsheets"),
        FileKind.Presentation => Say("Præsentationer", "Presentations"),
        FileKind.Video => Say("Videoer", "Videos"),
        FileKind.Audio => Say("Lyd", "Audio"),
        FileKind.Archive => Say("Zip-filer", "Zip files"),
        FileKind.Installer => Say("Programmer", "Programs"),
        FileKind.Code => Say("Kode", "Code"),
        _ => null,
    };

    private static bool IsScreenshot(LooseFile file) =>
        file.Kind == FileKind.Image && ScreenshotName().IsMatch(TextNormalizer.Normalize(file.Name));

    /// <summary>The name of a program is not a topic, and a file of an unknown kind stays.</summary>
    private static bool HasTopic(LooseFile file) => file.Kind is not (FileKind.Installer or FileKind.Other) && !IsScreenshot(file);

    /// <summary>
    /// Takes the word most files share, then the next one among the files that are left. Names of companies, courses
    /// and projects count for more than ordinary words: they are written with a capital in the middle of a name, or
    /// are short codes such as "P3".
    /// </summary>
    private static IEnumerable<(string Folder, IReadOnlySet<LooseFile> Files)> NewTopics(
        IReadOnlyList<LooseFile> files, Dictionary<LooseFile, Dictionary<string, NameWord>> words, int total, string rootName)
    {
        var left = files.Where(HasTopic).ToList();

        // What the folder is about already, and whose computer it is, tells no files apart.
        var given = Tokens(rootName).Concat(Tokens(Environment.UserName)).Select(token => FolderNames.Stem(Normal(token))).ToHashSet(StringComparer.Ordinal);
        for (var i = 0; i < MaxNewTopics; i++)
        {
            var best = left
                .SelectMany(file => words[file].Values.Where(word => word.CanBeTopic && !given.Contains(word.Stem)).Select(word => (File: file, Word: word)))
                .GroupBy(pair => pair.Word.Stem)
                .Where(group => group.Count() >= FilesForTopic && group.Count() < total)
                .OrderByDescending(group => group.Count() * (group.Any(pair => pair.Word.IsName) ? 1.5 : 1))
                .ThenByDescending(group => group.Key.Length)
                .ThenBy(group => group.Key, StringComparer.Ordinal)
                .FirstOrDefault();
            if (best is null)
            {
                yield break;
            }

            var spelling = best.GroupBy(pair => pair.Word.Written).OrderByDescending(group => group.Count()).ThenBy(group => group.Key, StringComparer.Ordinal).First().Key;
            var members = best.Select(pair => pair.File).ToHashSet();
            left.RemoveAll(members.Contains);
            if (FolderNames.Clean(char.ToUpperInvariant(spelling[0]) + spelling[1..]) is { } name)
            {
                yield return (name, members);
            }
        }
    }

    private sealed record NameWord(string Stem, string Written, bool CanBeTopic, bool IsName);

    /// <summary>The words of a file name by their stem.</summary>
    private static Dictionary<string, NameWord> NameWords(LooseFile file)
    {
        var words = new Dictionary<string, NameWord>(StringComparer.Ordinal);
        var tokens = Tokens(Path.GetFileNameWithoutExtension(file.Name));
        for (var i = 0; i < tokens.Count; i++)
        {
            var normal = Normal(tokens[i]);
            var isCode = ShortCode().IsMatch(normal);
            var isAcronym = tokens[i].Length is 3 or 4 && tokens[i].All(char.IsUpper);
            var canBeTopic = !IsEmptyWord(normal) && (isCode || isAcronym || (normal.Length >= 4 && normal.All(char.IsLetter) && HasVowel().IsMatch(normal)));
            var isName = isCode || isAcronym || (i > 0 && char.IsUpper(tokens[i][0]));
            words.TryAdd(FolderNames.Stem(normal), new NameWord(FolderNames.Stem(normal), tokens[i], canBeTopic, isName));
        }

        return words;
    }

    /// <summary>Splits "NovafiktLønseddel_2026" into Novafikt, Lønseddel and 2026, but keeps P3 as one word.</summary>
    private static List<string> Tokens(string name) => [.. WordInName().Matches(name).Select(match => match.Value)];

    private static HashSet<string> WithStems(string[] words) => [.. words, .. words.Select(FolderNames.Stem)];

    private static string Normal(string token) => TextNormalizer.Normalize(token);

    private static bool IsEmptyWord(string normal) =>
        normal.Length < 2 || normal.All(char.IsDigit) || Generic.Contains(normal) || Generic.Contains(FolderNames.Stem(normal)) || Small.Contains(normal) || Technical().IsMatch(normal);

    [GeneratedRegex(@"\p{Lu}+\d{1,2}(?![\p{L}\d])|\p{Lu}+(?!\p{Ll})|\p{Lu}?\p{Ll}+\d{1,2}(?![\p{L}\d])|\p{Lu}?\p{Ll}+|[\p{L}\d]+")]
    private static partial Regex WordInName();

    [GeneratedRegex(@"^[a-z]{1,2}\d{1,2}$")]
    private static partial Regex ShortCode();

    /// <summary>Versions, paper sizes and formats look like codes but say nothing about the topic.</summary>
    [GeneratedRegex(@"^(v\d+|a[0-6]|mp[34]|x\d+|h26[45]|\d+[a-z]+)$")]
    private static partial Regex Technical();

    [GeneratedRegex("[aeiouy]")]
    private static partial Regex HasVowel();

    [GeneratedRegex(@"skaermbillede|skaermklip|skaermdump|screen ?shot|^(screen|snip|capture)[ _-]?\d")]
    private static partial Regex ScreenshotName();

    [GeneratedRegex(@"setup|install|update|x64|x86|amd64|arm64|win(32|64)|\d+[-_]?bit|\d+\.\d+", RegexOptions.IgnoreCase)]
    private static partial Regex InstallerName();
}
