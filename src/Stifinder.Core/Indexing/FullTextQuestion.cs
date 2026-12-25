using System.Text;

namespace Stifinder.Core.Indexing;

/// <summary>
/// Turns search terms into the query language of SQLite FTS5. The terms are typed by the user, so only their letters
/// and digits are used, inside quotes, where nothing has a meaning of its own.
/// </summary>
internal static class FullTextQuestion
{
    private const int MostTerms = 200;
    private const int MostWords = 32;
    private const int ShortestBeginning = 4;

    public static string From(IEnumerable<string> terms)
    {
        var question = new StringBuilder();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var term in terms)
        {
            var words = Words(term);
            if (words.Count == 0 || !seen.Add(string.Join(' ', words)))
            {
                continue;
            }

            if (question.Length > 0)
            {
                question.Append(" OR ");
            }

            question.Append('"').AppendJoin(' ', words).Append('"');
            if (words[^1].Length >= ShortestBeginning)
            {
                question.Append(" *"); // also words that begin with it
            }

            if (seen.Count >= MostTerms)
            {
                break;
            }
        }

        return question.ToString();
    }

    private static List<string> Words(string term)
    {
        var words = new List<string>();
        var start = -1;
        for (var i = 0; i <= term.Length && words.Count < MostWords; i++)
        {
            var inWord = i < term.Length && char.IsLetterOrDigit(term[i]);
            if (inWord && start < 0)
            {
                start = i;
            }
            else if (!inWord && start >= 0)
            {
                words.Add(term[start..i]);
                start = -1;
            }
        }

        return words;
    }
}
