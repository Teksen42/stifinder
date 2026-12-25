using Stifinder.Core.Model;

namespace Stifinder.Cli.Measuring;

/// <summary>
/// What the search is compared with: every word has to be somewhere in the name, as when one types in Windows'
/// Explorer, and the newest comes first. It is a little kinder than Windows, because a word may begin anywhere.
/// </summary>
internal static class WindowsNameSearch
{
    /// <summary>
    /// Words nobody would type in Explorer. Without them the comparison is fair: a whole question almost never fits
    /// a file name, so the plain baseline is close to zero whatever the search does.
    /// </summary>
    private static readonly HashSet<string> SmallWords = new(
        """
        find finde vis vise søg søge hent åbn hvor hvad hvilken hvilket hvilke hvornår hvem er var bliver blev har havde
        kan kunne skal skulle vil ville ligger lå jeg du vi mig dig os min mit mine din dit dine vores den det de der
        som en et af at til fra for med om på i og eller den her dem alle noget nogle filen fil filer dokument dokumentet
        gerne lige nu så ikke
        """.Split([' ', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries),
        StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyList<FileEntry> Search(IReadOnlyList<FileEntry> entries, string question, bool withoutSmallWords)
    {
        var words = question
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Select(word => word.Trim('?', '!', '.', ',', ':', ';', '"', '\'', '(', ')', '|', '»', '«', '”', '“'))
            .Where(word => word.Length > 0 && !(withoutSmallWords && SmallWords.Contains(word)))
            .ToList();
        return words.Count == 0
            ? []
            :
            [
                .. entries
                    .Where(entry => words.All(word => entry.Name.Contains(word, StringComparison.OrdinalIgnoreCase)))
                    .OrderByDescending(entry => entry.ModifiedUtc)
                    .ThenBy(entry => entry.Path, StringComparer.OrdinalIgnoreCase),
            ];
    }
}
