using Stifinder.Core.Model;
using Stifinder.Core.Text;
using static Stifinder.Core.Text.Speech;

namespace Stifinder.Core.Search;

/// <content>What the user is told about a hit: how sure it is, what to highlight, and why it was found.</content>
internal sealed partial class Ranking
{
    /// <summary>What <see cref="SearchHit.Fit"/> says: how much of the question the file answers.</summary>
    private double HowWell(Ranked hit)
    {
        var asked = _evidence.Exists(evidence => evidence.IsDemand) ? _evidence.Where(evidence => evidence.IsDemand).ToList() : _evidence;
        if (asked.Count == 0)
        {
            return 1; // only filters, and the file is within them
        }

        double total = 0, answered = 0, there = 0;
        foreach (var evidence in asked)
        {
            var weight = evidence.Weight > 0 ? evidence.Weight : evidence.TopWeight; // found nowhere, so as rare as can be
            var match = Certainty(evidence, hit.Entry);
            var mayBeTrue = match <= 0 && IsExcused(evidence, hit.Entry) ? Excused : 0;
            total += weight;
            answered += weight * Math.Max(match, mayBeTrue);
            there += weight * (match > 0 ? 1 : mayBeTrue);
        }

        return answered / total * (there / total) * (hit.Relaxed ? 0.35 : 1);
    }

    /// <summary>
    /// The best sign that the file has what one word asks for. Unlike in <see cref="Match"/>, many weak signs do not make a
    /// strong one, and a name with only a related word or a loose part of the word says less than a text with the word itself.
    /// </summary>
    private double Certainty(Evidence evidence, int entry)
    {
        var name = evidence.Name[entry] / evidence.TopWeight;
        var folder = evidence.Folder[_names.FolderOf[entry]] * InFolder / evidence.TopWeight;
        name *= name <= Synonyms.Related ? OnlyRelated : 1;
        var best = Math.Min(1, Math.Max(Math.Max(name, folder), Math.Max(evidence.Text[entry], evidence.Both?[entry] ?? 0) / evidence.TopWeight));

        // With another word that fits, as in "aftalen med cykelbutikken", the first half is a sign that it is the right one.
        return evidence.OnlyFirst?.Contains(entry) == true && _evidence.Count(other => other.IsDemand) == 1 ? best * OnlyRelated : best;
    }

    public SearchHit Describe(Ranked hit, bool withSnippet)
    {
        var entry = _names.Entries[hit.Entry];
        var terms = _evidence.Select(evidence => (IReadOnlyList<string>)[.. evidence.Terms.Where(term => !term.Text.StartsWith('.')).Select(term => term.Text)]).ToList();
        string? snippet = null;
        IReadOnlyList<TextSpan> snippetHighlights = [];
        if (withSnippet && _evidence.Any(evidence => evidence.Text[hit.Entry] > 0) &&
            _index.GetText(entry.Id) is { } text && Snippets.Make(text, terms) is { } made)
        {
            (snippet, snippetHighlights) = made;
        }

        return new SearchHit(entry, hit.Score, HighlightName(hit.Entry), snippet, snippetHighlights, Reason(hit)) { Fit = HowWell(hit) };
    }

    private List<TextSpan> HighlightName(int i)
    {
        var entry = _names.Entries[i];
        var spans = new List<TextSpan>();
        if (_evidence.All(evidence => evidence.Name[i] <= 0))
        {
            return spans;
        }

        var name = entry.IsFolder ? entry.Name : NameTokenizer.WithoutExtension(entry.Name, entry.Extension);
        foreach (var word in NameTokenizer.Tokenize(name))
        {
            foreach (var evidence in _evidence.Where(evidence => evidence.Name[i] > 0))
            {
                foreach (var term in evidence.Terms)
                {
                    HighlightWord(spans, name, word, term, evidence.TopWeight);
                }
            }
        }

        return Snippets.Merge(spans);
    }

    private static void HighlightWord(List<TextSpan> spans, string name, NameWord word, SearchTerm term, double topWeight)
    {
        foreach (var part in term.Text.Split(' '))
        {
            var (at, length, quality) = WordMatch.Locate(part, word.Text);
            if (quality * term.Weight >= 0.25 * topWeight)
            {
                var span = TextNormalizer.NormalizeWithMap(name.Substring(word.Start, word.Length)).ToOriginal(at, length);
                spans.Add(new TextSpan(word.Start + span.Start, span.Length));
            }
        }
    }

    private string Reason(Ranked hit)
    {
        if (_evidence.Count == 0)
        {
            return FilterReason(hit.Entry);
        }

        bool name = false, text = false, mistake = false, partly = false;
        string? folder = null;
        var missed = new List<string>();
        foreach (var evidence in _evidence)
        {
            double inName = evidence.Name[hit.Entry];
            double inText = evidence.Text[hit.Entry];
            var inFolder = evidence.Folder[_names.FolderOf[hit.Entry]] * InFolder;
            if (inName <= 0 && inText <= 0 && inFolder <= 0)
            {
                if (evidence.IsDemand)
                {
                    missed.Add(evidence.Group.Label);
                }
            }
            else if (inName >= inText && inName >= inFolder)
            {
                name = true;
                mistake |= evidence.Mistakes.Count > 0;
                partly |= evidence.IsDemand && Certainty(evidence, hit.Entry) < SearchResult.LowestFit ||
                    (evidence.Terms.Count > 0 && QueryParser.Halves(evidence.Terms[0].Text) is not null && !evidence.IsPhrase && inName < 0.7 * evidence.TopWeight && (evidence.Both?[hit.Entry] ?? 0) <= 0);
            }
            else if (inFolder >= inText)
            {
                folder ??= FolderName(evidence, _names.FolderOf[hit.Entry]);
            }
            else
            {
                text = true;
            }
        }

        var parts = new List<string>();
        if (name)
        {
            parts.Add(mistake ? Say("Navnet ligner", "The name is close") : partly ? Say("Navnet passer delvist", "The name fits in part") : Say("Navnet passer", "The name fits"));
        }

        if (text)
        {
            parts.Add(_names.Entries[hit.Entry].IsFolder ? (parts.Count == 0 ? Say("Filerne i mappen passer", "The files in the folder fit") : Say("filerne i mappen passer", "the files in the folder fit"))
                : parts.Count == 0 ? Say("Står inde i filen", "It is inside the file") : Say("resten står inde i filen", "the rest is inside the file"));
        }

        if (folder is not null && parts.Count < 2)
        {
            parts.Add((parts.Count == 0 ? Say("Ligger i mappen ", "In the folder ") : Say("ligger i mappen ", "in the folder ")) + folder);
        }

        var reason = parts.Count == 0 ? Say("Datoen passer", "The date fits") : string.Join(", ", parts);
        return hit.Relaxed ? reason + Say(", men ikke det andet, du bad om", ", but not the rest of what you asked for")
            : missed.Count > 0 ? Say($"{reason}, men ikke {string.Join(" og ", missed)}", $"{reason}, but not {string.Join(" and ", missed)}")
            : reason;
    }

    private string FolderName(Evidence evidence, int folder)
    {
        // Up to where the match was made: a folder below only has what it got from its parent.
        while (_names.Folders[folder].Parent is >= 0 and var parent && evidence.Folder[parent] * FolderFade >= evidence.Folder[folder] - 1e-6)
        {
            folder = parent;
        }

        return _names.Folders[folder].Name;
    }

    private string FilterReason(int i)
    {
        var entry = _names.Entries[i];
        if (_query.Sort is SortOrder.Largest or SortOrder.Smallest || _query.MinSize is not null || _query.MaxSize is not null)
        {
            return entry.IsFolder && IsEmptyFolder(entry) ? Say("Mappen er tom", "The folder is empty") : Say("Fylder ", "Takes up ") + Size(SizeOf(entry));
        }

        if (_query.FromUtc is not null || _query.ToUtc is not null || _query.Sort != SortOrder.Relevance)
        {
            return Say("Datoen passer", "The date fits");
        }

        return _allowedFolders is not null ? Say("Ligger i mappen ", "In the folder ") + _query.FolderHint : FileKinds.NameOf(entry.Kind);
    }

    private static string Size(long bytes)
    {
        return bytes switch
        {
            >= 1L << 30 => string.Create(Culture, $"{bytes / (double)(1L << 30):0.#} GB"),
            >= 1L << 20 => string.Create(Culture, $"{bytes / (double)(1L << 20):0.#} MB"),
            >= 1L << 10 => string.Create(Culture, $"{bytes / (double)(1L << 10):0} KB"),
            _ => $"{bytes} {Say("byte", bytes == 1 ? "byte" : "bytes")}",
        };
    }
}
