using Stifinder.Core.Model;
using Stifinder.Core.Text;
using static Stifinder.Core.Text.Speech;

namespace Stifinder.App.Demo;

/// <summary>A small stand-in for the real search: enough to try the window, with an invented answer from Claude.</summary>
internal sealed class DemoSearch(DemoIndex index, IAssistant assistant) : ISmartSearch
{
    private static readonly HashSet<string> Filler = [.. "find min mit mine en et den det der de fra til i paa med om og for har jeg hvor er ligger vis mig som sidste uge denne uges alle nyeste my the from where is are in of and with for about last week this latest newest employment".Split(' ')];

    private static readonly string[][] Synonyms =
    [
        ["kontrakt", "ansaettelseskontrakt", "aftale", "lejekontrakt", "gruppekontrakt", "contract"],
        ["loenseddel", "loensedler", "loen"],
        ["kvittering", "faktura", "regning"],
        ["bolig", "lejekontrakt", "husleje"],
        ["eksamen", "eksamensplan"],
        ["contract", "agreement", "lease"],
        ["payslip", "payslips", "salary"],
        ["receipt", "invoice", "bill"],
        ["housing", "lease", "rent"],
    ];

    public SearchResult SearchLocal(string question, int limit = 200, CancellationToken cancellationToken = default)
    {
        var started = TimeProvider.System.GetTimestamp();
        var query = Understand(question);
        var hits = Find(mayMiss: false);
        if (hits.Count == 0 && query.Groups.Count > 1)
        {
            hits = Find(mayMiss: true);
        }

        hits.Sort((a, b) => a.Score == b.Score ? b.Entry.ModifiedUtc.CompareTo(a.Entry.ModifiedUtc) : b.Score.CompareTo(a.Score));
        return new(query, [.. hits.Take(limit)], hits.Count, TimeProvider.System.GetElapsedTime(started));

        List<SearchHit> Find(bool mayMiss)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return [.. index.Snapshot().Select(entry => Match(entry, query, mayMiss)).OfType<SearchHit>()];
        }
    }

    public async Task<SmartAnswer> AskAsync(string question, CancellationToken cancellationToken = default)
    {
        var result = SearchLocal(question, cancellationToken: cancellationToken);
        if (!assistant.IsReady)
        {
            return new(result, false, null, null, null);
        }

        await Task.Delay(1500, cancellationToken);
        if (result.Hits.Count == 0)
        {
            return new(result, true, null, null, Say("Claude fandt heller ikke noget, der passer.", "Claude did not find anything that fits either."));
        }

        if (result.NothingFits)
        {
            return new(result, true, Say("Ingen af filerne nævner det, du spørger om.", "None of the files mention what you ask about."), null, null);
        }

        var best = result.Hits.FirstOrDefault(hit => index.GetText(hit.Entry.Id)?.StartsWith(Say("Ansættelseskontrakt", "Employment contract"), StringComparison.Ordinal) == true && (question.Contains("kontrakt", StringComparison.OrdinalIgnoreCase) || question.Contains("contract", StringComparison.OrdinalIgnoreCase))) ?? result.Hits[0];
        var explanation = best.Entry.Name.StartsWith(Say("Aftale", "Agreement"), StringComparison.Ordinal)
            ? Say(
                "Det er din underskrevne ansættelseskontrakt med Novafikt. Filen hedder noget andet, men den ligger i Overførsler sammen med en kopi fra samme dag.",
                "It is your signed employment contract with Novafikt. The file has another name, but it is in Downloads together with a copy from the same day.")
            : Say(
                $"Den passer bedst til det, du spørger om, og er ændret senest af de {result.Hits.Count}, der ligner.",
                $"It fits your question best, and it is the latest changed of the {result.Hits.Count} that look alike.");
        return new(result, true, explanation, best.Entry.Id, null);
    }

    private static SearchQuery Understand(string question)
    {
        var normalized = TextNormalizer.Normalize(question);
        var words = TextNormalizer.Words(question);
        var kinds = new HashSet<FileKind>();
        var groups = new List<TermGroup>();
        foreach (var word in words)
        {
            switch (word)
            {
                case "pdf" or "pdfer":
                    kinds.Add(FileKind.Pdf);
                    break;
                case "billede" or "billeder" or "picture" or "pictures":
                    kinds.Add(FileKind.Image);
                    break;
                case "regneark" or "excel" or "spreadsheet" or "spreadsheets":
                    kinds.Add(FileKind.Spreadsheet);
                    break;
                case "er" when kinds.Count > 0:
                    break;
                default:
                    if (!Filler.Contains(word))
                    {
                        var family = Array.Find(Synonyms, set => set[0].StartsWith(word, StringComparison.Ordinal) && word.Length > 3);
                        groups.Add(new(Original(question, word), [new(word), .. (family ?? []).Where(other => other != word).Select(other => new SearchTerm(other, 0.6))]));
                    }

                    break;
            }
        }

        DateTime? from = normalized.Contains("uge", StringComparison.Ordinal) || words.Contains("week") ? DateTime.UtcNow.AddDays(-7) : null;
        return new(question, groups, kinds, new HashSet<string>(), from, null, null, SortOrder.Relevance);
    }

    private static string Original(string question, string word) =>
        question.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(part => TextNormalizer.Normalize(part).Contains(word, StringComparison.Ordinal)) ?? word;

    /// <summary>A hit has every word in the question. With <paramref name="mayMiss"/> one word is enough, but then it does not fit well.</summary>
    private SearchHit? Match(FileEntry entry, SearchQuery query, bool mayMiss)
    {
        if (query.IsEmpty
            || (query.Kinds.Count > 0 && !query.Kinds.Contains(entry.Kind))
            || (query.FromUtc is { } from && (entry.ModifiedUtc < from || entry.IsFolder)))
        {
            return null;
        }

        var name = TextNormalizer.NormalizeWithMap(entry.Name);
        var folder = TextNormalizer.Normalize(entry.Directory[DemoWorld.User.Length..]);
        var original = index.GetText(entry.Id)?.Split('\n')[0]; // the first line is enough for a hit
        var text = original is null ? null : TextNormalizer.NormalizeWithMap(original);
        var (nameSpans, textSpans) = (new List<TextSpan>(), new List<TextSpan>());
        double score = 0;
        var inName = false;
        var inText = false;
        foreach (var group in query.Groups)
        {
            double best = 0;
            foreach (var term in group.Alternatives)
            {
                if (Mark(name, term.Text, nameSpans))
                {
                    best = Math.Max(best, 3 * term.Weight);
                    inName = true;
                }

                if (text is not null && Mark(text, term.Text, textSpans))
                {
                    best = Math.Max(best, 2 * term.Weight);
                    inText = true;
                }

                if (folder.Contains(term.Text, StringComparison.Ordinal))
                {
                    best = Math.Max(best, term.Weight);
                }
            }

            if (best == 0 && !mayMiss)
            {
                return null;
            }

            score += best;
        }

        if (score == 0 && query.Groups.Count > 0)
        {
            return null;
        }

        var reason = (inName, inText) switch
        {
            (true, true) => Say("Navn og indhold", "Name and contents"),
            (true, false) => Say("Navnet passer", "The name fits"),
            (false, true) => Say("Står i filen", "Is in the file"),
            _ => query.Groups.Count == 0 ? Say("Fra den sidste uge", "From the last week") : Say("Mappen passer", "The folder fits"),
        };
        return new(entry, score, Merge(nameSpans), original, Merge(textSpans), reason) { Fit = mayMiss ? 0.2 : 1 };
    }

    private static bool Mark(MappedText text, string term, List<TextSpan> spans)
    {
        var found = false;
        for (var at = text.Text.IndexOf(term, StringComparison.Ordinal); at >= 0; at = text.Text.IndexOf(term, at + term.Length, StringComparison.Ordinal))
        {
            if (at > 0 && char.IsLetterOrDigit(text.Text[at - 1]))
            {
                continue;
            }

            spans.Add(text.ToOriginal(at, term.Length));
            found = true;
        }

        return found;
    }

    private static List<TextSpan> Merge(List<TextSpan> spans)
    {
        var result = new List<TextSpan>();
        foreach (var span in spans.OrderBy(span => span.Start).ThenByDescending(span => span.Length))
        {
            if (result.Count == 0 || span.Start >= result[^1].Start + result[^1].Length)
            {
                result.Add(span);
            }
        }

        return result;
    }
}
