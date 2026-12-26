using System.Text.RegularExpressions;
using Stifinder.Core.Model;
using Stifinder.Core.Text;
using static Stifinder.Core.Text.Speech;

namespace Stifinder.Core.Search;

/// <summary>
/// Reads a question in plain Danish or English. Time, places and kinds of files become filters; the words that are
/// left become groups, each with the other ways the same thing may be written.
/// <see cref="SearchQuery.FromUtc"/> is included in the period and <see cref="SearchQuery.ToUtc"/> is not.
/// </summary>
/// <param name="zone">The user's time zone, which "i går" is understood in. The computer's own when left out.</param>
public sealed partial class QueryParser(TimeZoneInfo? zone = null)
{
    // Below SoftWords.Demand: a year or a number says which one of several files, not what the file is.
    private const double PeriodWeight = 0.5;
    private const double NumberWeight = 0.5;
    private const double ProjectWeight = 0.6;
    private const double ContentWeight = 0.6; // for "papirer" in "mappen med papirer om huset"

    /// <summary>The half of a compound that only says what kind of paper it is.</summary>
    private const double LoosePart = 0.3;
    private const int LongestWord = 40;
    private const int MostGroups = 16;

    private static readonly Dictionary<string, string> Ordinals = new(StringComparer.Ordinal)
    {
        ["foerste"] = "1",
        ["first"] = "1",
        ["anden"] = "2",
        ["andet"] = "2",
        ["second"] = "2",
        ["tredje"] = "3",
        ["third"] = "3",
        ["fjerde"] = "4",
        ["fourth"] = "4",
        ["femte"] = "5",
        ["fifth"] = "5",
        ["sjette"] = "6",
        ["sixth"] = "6",
        ["syvende"] = "7",
        ["seventh"] = "7",
        ["ottende"] = "8",
        ["eighth"] = "8",
        ["niende"] = "9",
        ["ninth"] = "9",
        ["tiende"] = "10",
        ["tenth"] = "10",
    };

    private static readonly Lazy<SearchQuery> FirstQuestion = new(() =>
        new QueryParser(TimeZoneInfo.Utc).Parse("find min gamle elregning fra marts sidste år i mappen papirer", new DateTime(2026, 1, 1)));

    private readonly TimeZoneInfo _zone = zone ?? TimeZoneInfo.Local;

    /// <summary>
    /// The first question a program reads takes a fifth of a second, because the word lists and all the patterns are made
    /// ready. Call this from a background thread, for example while the index is loaded, and the user does not wait for it.
    /// </summary>
    public static void Prepare() => _ = FirstQuestion.Value;

    public SearchQuery Parse(string question, DateTime nowLocal)
    {
        ArgumentNullException.ThrowIfNull(question);
        var mapped = TextNormalizer.NormalizeWithMap(question);
        var text = mapped.Text;
        var groups = new List<TermGroup>();

        var folder = TakeQuotedFolder(ref text, question, mapped);
        TakeQuotes(ref text, question, mapped, groups);
        var time = TimeWords.Read(text, nowLocal);
        var size = SizeWords.Read(time.Text);
        text = size.Text;
        folder ??= TakeFolder(ref text, question, mapped);

        var sort = time.Sort == SortOrder.Relevance ? size.Sort : time.Sort;
        string[] words = [.. Tokenize(mapped.Text).Select(token => token.Text)];
        var isEnglish = EnglishQuestion.IsEnglish(words);
        var tokens = WithRoles(Tokenize(text), isEnglish);
        var anywhere = WithRoles(Tokenize(SizeWords.WithoutEverywhere(text)), isEnglish);
        if (sort != SortOrder.Relevance || size.Min is not null || size.Max is not null || anywhere.TrueForAll(token => IsFiller(token) || SaysOnlyWhatKind(token)))
        {
            tokens = anywhere;
        }

        var kinds = new HashSet<FileKind>();
        var extensions = new HashSet<string>(StringComparer.Ordinal);
        ReadWords(tokens, EnglishQuestion.MayBeEnglish(words), question, mapped, groups, kinds, extensions, ref folder);

        if (groups.Count == 0 && Downloaded().IsMatch(text))
        {
            folder ??= "Downloads";
        }

        // "Nyeste version af min rapport" is the newest report, and not the one with "version" in its name.
        if (sort is SortOrder.Newest or SortOrder.Oldest && groups.Exists(group => !SoftWords.IsVersion(group.Alternatives[0].Text)))
        {
            groups.RemoveAll(group => SoftWords.IsVersion(group.Alternatives[0].Text));
        }

        var query = new SearchQuery(
            question,
            Distinct(groups),
            kinds,
            extensions,
            ToUtc(time.Period.From),
            ToUtc(time.Period.To),
            folder,
            sort == SortOrder.Relevance && size.Min is not null && groups.Count == 0 ? SortOrder.Largest : sort)
        {
            MinSize = size.Min,
            MaxSize = size.Max,
            AsksWhereAll = WhereAll().IsMatch(text),
            PeriodNames = time.Names,
        };

        if (query.IsEmpty && query.Sort == SortOrder.Relevance && tokens.Count > 0)
        {
            // Nothing but filler, so take the words as they are.
            query = query with
            {
                Groups = Distinct([.. tokens.Select(token => new TermGroup(Original(question, mapped, token.Start, token.Length), Expand(token.Text)))]),
            };
        }

        return query;
    }

    /// <summary>Turns Claude's reading into a query. The first way to write a thing also gets the search's own synonyms.</summary>
    public SearchQuery FromInterpretation(string raw, Interpretation interpretation)
    {
        ArgumentNullException.ThrowIfNull(raw);
        ArgumentNullException.ThrowIfNull(interpretation);
        var groups = new List<TermGroup>();
        foreach (var words in interpretation.Groups)
        {
            var clean = words
                .Select(word => (Label: word.Trim(), Text: string.Join(' ', TextNormalizer.Words(word))))
                .Where(word => word.Text.Length > 0)
                .ToList();
            if (clean.Count == 0 || clean.All(word => FillerWords.Contains(word.Text)))
            {
                continue;
            }

            var alternatives = new Alternatives();
            alternatives.Add(Expand(clean[0].Text), 1);
            foreach (var other in clean.Skip(1))
            {
                alternatives.Add(other.Text, 0.85);
            }

            groups.Add(new TermGroup(clean[0].Label, alternatives.ToList()));
        }

        var from = interpretation.From;
        var to = interpretation.To;
        if (from > to)
        {
            (from, to) = (to, from);
        }

        var last = to is null || to == DateOnly.MaxValue ? null : to?.AddDays(1).ToDateTime(TimeOnly.MinValue);
        var size = SizeWords.Read(TextNormalizer.Normalize(raw)); // there is no place for it in the interpretation
        var sort = interpretation.Sort != SortOrder.Relevance ? interpretation.Sort
            : size.Min is not null && groups.Count == 0 ? SortOrder.Largest
            : size.Sort;
        return new SearchQuery(
            raw,
            Distinct(groups),
            interpretation.Kinds.ToHashSet(),
            interpretation.Extensions.Select(extension => extension.Trim().TrimStart('*', '.').ToLowerInvariant()).Where(extension => extension.Length > 0).ToHashSet(StringComparer.Ordinal),
            ToUtc(from?.ToDateTime(TimeOnly.MinValue)),
            ToUtc(last),
            string.IsNullOrWhiteSpace(interpretation.FolderHint) ? null : interpretation.FolderHint.Trim(),
            sort)
        {
            MinSize = size.Min,
            MaxSize = size.Max,
        };
    }

    // ---- Words ----

    /// <summary>A word in the question, normalized, with its place in the normalized text.</summary>
    private readonly record struct Token(string Text, int Start, int Length, bool IsExtension, bool NextToPrevious)
    {
        public int End => Start + Length;

        /// <summary>What the word does in the question when it is English.</summary>
        public EnglishRole Role { get; init; }

        /// <summary>"t" in "didn't" and "s" in "Ida's". <see cref="Text"/> ends at the apostrophe.</summary>
        public string AfterApostrophe { get; init; } = "";
    }

    private static List<Token> WithRoles(List<Token> tokens, bool isEnglish)
    {
        if (!isEnglish)
        {
            return tokens;
        }

        var roles = EnglishQuestion.Read([.. tokens.Select(token => token.Text)], [.. tokens.Select(token => token.AfterApostrophe)], [.. tokens.Select(token => !token.NextToPrevious)]);
        return [.. tokens.Select((token, i) => token with { Role = roles[i] })];
    }

    private static bool IsFiller(Token token) => token.Role == EnglishRole.None ? FillerWords.Contains(token.Text) : token.Role == EnglishRole.Filler;

    private static void ReadWords(
        List<Token> tokens, bool mayBeEnglish, string question, MappedText mapped, List<TermGroup> groups, HashSet<FileKind> kinds, HashSet<string> extensions, ref string? folder)
    {
        var wantsFolder = tokens.Any(token => KindWords.Find(token.Text)?.Kind == FileKind.Folder);
        var hasName = tokens.Any(token => !token.IsExtension && !KindWords.IsProjectWord(token.Text) && IsName(token));
        var documentsOnly = false;
        bool SaysMore(Token token) => !token.IsExtension && !IsFiller(token) && token.Role != EnglishRole.Helps && !SoftWords.IsContent(token.Text) && KindWords.Find(token.Text) is null;
        Token? place = null;
        for (var i = 0; i < tokens.Count && groups.Count < MostGroups; i++)
        {
            var token = tokens[i];
            if (token.IsExtension)
            {
                extensions.UnionWith(KindWords.Siblings(token.Text));
                continue;
            }

            if (Phrase(tokens, i) is { } phrase)
            {
                groups.Add(new TermGroup(Original(question, mapped, token.Start, tokens[i + phrase.Count - 1].End - token.Start), phrase.Alternatives));
                i += phrase.Count - 1;
                continue;
            }

            var next = i + 1 < tokens.Count && tokens[i + 1].NextToPrevious ? tokens[i + 1].Text : "";
            if (KindWords.Language(token.Text) is { } language && (KindWords.IsCodeWord(next) || (tokens.Count == 1 && token.Text[^1] is '#' or '+')))
            {
                extensions.UnionWith(language);
                i++;
                continue;
            }

            if (KindWords.Find(token.Text) is { } kind && (!wantsFolder || kind.Kind == FileKind.Folder))
            {
                if (kind.Kind is { } fileKind)
                {
                    kinds.Add(fileKind);
                }

                extensions.UnionWith(kind.Extensions ?? []);
                i += KindWords.IsFileWord(next) && kind.Kind != FileKind.Folder ? 1 : 0;
                if (kind.KeepWord)
                {
                    groups.Add(new TermGroup(Original(question, mapped, token.Start, token.Length), Expand(token.Text)));
                }

                continue;
            }

            if (KindWords.IsDocumentWord(token.Text) && !(next.Length > 0 && char.IsAsciiDigit(next[0])))
            {
                documentsOnly = true;
                place ??= token;
                continue;
            }

            if (token.Text is "downloads" or "download" or "overfoersler" && folder is null)
            {
                if (wantsFolder)
                {
                    place = token;
                    continue;
                }

                folder = "Downloads";
                continue;
            }

            // "Andet semester" is number two, but "noget andet" is nothing.
            var isFiller = Ordinals.ContainsKey(token.Text) ? next.Length == 0 || IsFiller(tokens[i + 1]) : IsFiller(token);
            if (!isFiller)
            {
                var terms = token.Role != EnglishRole.None ? ExpandEnglish(token)
                    : mayBeEnglish && EnglishWords.IsOnlyEnglish(token.Text) ? WithEnglish(token.Text, Expand(token.Text))
                    : Expand(token.Text);
                if (token.Role == EnglishRole.None && SoftWords.Weight(token.Text) >= 1 && SoftWords.IsActionByPlace(token.Text, [.. tokens.Take(i).Select(before => before.Text)]))
                {
                    terms = Scale(terms, SoftWords.ActionWeight);
                }

                if (wantsFolder && SoftWords.IsContent(token.Text) && tokens.Any(SaysMore))
                {
                    terms = Scale(terms, ContentWeight);
                }

                var isProject = hasName && KindWords.IsProjectWord(token.Text);
                groups.Add(new TermGroup(
                    Original(question, mapped, token.Start, token.Length),
                    [.. isProject ? Scale(terms, ProjectWeight) : terms, .. WithNoun(tokens, i)])
                {
                    IsOrigin = IsOrigin(tokens, i),
                    IsProject = isProject,
                });
            }
        }

        // "Downloads mappen" is that folder itself, and not a folder in it.
        if (wantsFolder && groups.Count == 0 && folder is null && place is { } itself)
        {
            var name = itself.Text is "overfoersler" or "download" ? "downloads" : itself.Text;
            groups.Add(new TermGroup(Original(question, mapped, itself.Start, itself.Length), Expand(name)));
        }

        // Windows shows "Dokumenter" for a folder that is called Documents.
        if (wantsFolder && groups.Count == 1 && OtherLanguage(groups[0].Alternatives[0].Text) is { } other)
        {
            groups[0] = groups[0] with { Alternatives = [.. groups[0].Alternatives, new SearchTerm(other, WordMatch.Inflected)] };
        }

        if (documentsOnly && groups.Count == 0 && kinds.Count == 0 && extensions.Count == 0)
        {
            kinds.UnionWith([FileKind.Document, FileKind.Pdf, FileKind.Text, FileKind.Spreadsheet, FileKind.Presentation]);
        }
    }

    private static string? OtherLanguage(string place) => place switch
    {
        "documents" => "dokumenter",
        "dokumenter" => "documents",
        "pictures" => "billeder",
        "billeder" => "pictures",
        "desktop" => "skrivebord",
        "skrivebord" => "desktop",
        "music" => "musik",
        "musik" => "music",
        "downloads" => "overfoersler",
        _ => null,
    };

    /// <summary>True for a word that can be what something is called, and not a year, a kind of file or a word around the question.</summary>
    private static bool IsName(Token token) =>
        !IsFiller(token) && token.Role != EnglishRole.Helps && SoftWords.Weight(token.Text) >= 1 &&
        TimeWords.MonthNumber(token.Text) == 0 && !token.Text.All(char.IsAsciiDigit) && KindWords.Find(token.Text) is null;

    private static bool SaysOnlyWhatKind(Token token) =>
        token.IsExtension || KindWords.IsFileWord(token.Text) || KindWords.Find(token.Text) is { KeepWord: false };

    /// <summary>The first real word after "fra": "kontrakten fra min klub". A year or a month is a time and not a place.</summary>
    private static bool IsOrigin(List<Token> tokens, int at)
    {
        if (tokens[at].Text.All(char.IsAsciiDigit) || TimeWords.MonthNumber(tokens[at].Text) > 0)
        {
            return false;
        }

        for (var i = at - 1; i >= 0 && tokens[i + 1].NextToPrevious && IsFiller(tokens[i]); i--)
        {
            if (tokens[i].Text is "fra" or "from")
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>"3. semester", "third semester" and "uge 47" are one thing, so the number is also looked for together with its noun.</summary>
    private static IEnumerable<SearchTerm> WithNoun(List<Token> tokens, int at)
    {
        var token = tokens[at];
        var isOrdinal = Ordinals.TryGetValue(token.Text, out var number);
        number ??= token.Text;
        if (number.Length > 2 || !number.All(char.IsAsciiDigit))
        {
            yield break;
        }

        var after = at + 1 < tokens.Count && tokens[at + 1].NextToPrevious ? tokens[at + 1] : default;
        var before = at > 0 && token.NextToPrevious ? tokens[at - 1] : default;
        if (after.Text is not null && (isOrdinal || after.Start > token.End + 1) && IsNoun(after.Text))
        {
            yield return new SearchTerm($"{number} {DanishWords.KnownBase(after.Text) ?? after.Text}", 0.9);
        }
        else if (!isOrdinal && before.Text is not null && IsNoun(before.Text))
        {
            yield return new SearchTerm($"{DanishWords.KnownBase(before.Text) ?? before.Text} {number}", 0.9);
        }

        static bool IsNoun(string word) => word.Length >= 3 && !FillerWords.Contains(word) && !word.AsSpan().ContainsAnyInRange('0', '9');
    }

    /// <summary>Two or three words that are one thing: "cover letter", or a compound written apart, "leje kontrakt".</summary>
    private static (int Count, IReadOnlyList<SearchTerm> Alternatives)? Phrase(List<Token> tokens, int at)
    {
        for (var count = Math.Min(3, tokens.Count - at); count >= 2; count--)
        {
            var part = tokens.GetRange(at, count);
            if (part.Skip(1).Any(token => !token.NextToPrevious || token.IsExtension))
            {
                continue;
            }

            var spaced = string.Join(' ', part.Select(token => token.Text));
            if (EnglishWords.For(spaced) is { Count: > 0 } english)
            {
                var terms = new Alternatives();
                terms.Add(Expand(spaced), 1);
                terms.Add(english, 1);
                return (count, part.TrueForAll(token => token.Role is EnglishRole.Filler or EnglishRole.Helps) ? Scale(terms.ToList(), SoftWords.ActionWeight) : terms.ToList());
            }

            if (Synonyms.Knows(spaced))
            {
                if (part.TrueForAll(token => token.Role == EnglishRole.Filler))
                {
                    // "What am I supposed to do" is not about a to do list, and "how to clean the oven" may be in a manual.
                    return spaced == "how to" ? (count, Scale(Expand(spaced), SoftWords.ActionWeight)) : null;
                }

                return (count, Expand(spaced));
            }

            if (count == 2 && !part.Exists(token => IsFiller(token) || token.Text.Length < 3) && DanishWords.KnownBase(part[0].Text + part[1].Text) is { } joined)
            {
                var alternatives = new Alternatives();
                alternatives.Add(spaced, 1);
                alternatives.Add(Expand(joined), 0.95);
                return (count, alternatives.ToList());
            }
        }

        return null;
    }

    /// <summary>The word itself first, then its other forms, synonyms and the parts of a compound.</summary>
    internal static IReadOnlyList<SearchTerm> Expand(string word)
    {
        var terms = ExpandFully(word);
        return SoftWords.Weight(word) is < 1 and var weight ? Scale(terms, weight) : terms;
    }

    /// <summary>As <see cref="Expand"/>, but the role says how much the word counts, and it also gets rid of an English ending.</summary>
    private static List<SearchTerm> ExpandEnglish(Token token)
    {
        var alternatives = new Alternatives();
        alternatives.Add(WithEnglish(token.Text, ExpandFully(token.Text)), 1);
        if (!DanishWords.IsKnown(token.Text))
        {
            foreach (var word in EnglishQuestion.Bases(token.Text))
            {
                alternatives.Add(DanishWords.IsKnown(word) ? ExpandFully(word) : [new SearchTerm(word, 1)], 0.9);
            }
        }

        var weight = token.Role == EnglishRole.Helps ? SoftWords.ActionWeight : SoftWords.WeightInEnglish(token.Text);
        return weight < 1 ? Scale(alternatives.ToList(), weight) : alternatives.ToList();
    }

    private static List<SearchTerm> WithEnglish(string word, IReadOnlyList<SearchTerm> terms)
    {
        var alternatives = new Alternatives();
        alternatives.Add(terms, 1);
        alternatives.Add(EnglishWords.For(word), 1);
        return alternatives.ToList();
    }

    private static List<SearchTerm> Scale(IEnumerable<SearchTerm> terms, double factor) =>
        [.. terms.Select(term => term with { Weight = term.Weight * factor })];

    private static List<SearchTerm> ExpandFully(string word)
    {
        var alternatives = new Alternatives();
        if (NumberOrPeriod(word, alternatives))
        {
            return alternatives.ToList();
        }

        alternatives.Add(word, 1);
        if (word.Contains(' ', StringComparison.Ordinal))
        {
            alternatives.Add(WithoutLooseParts(Synonyms.For(word), word[(word.LastIndexOf(' ') + 1)..]), 1);
            return alternatives.ToList();
        }

        if (KindWords.Language(word) is { } language)
        {
            foreach (var extension in language)
            {
                alternatives.Add("." + extension, 0.5);
            }

            if (word == "c#")
            {
                alternatives.Add("csharp", 0.9);
            }
        }

        if (word.Length > LongestWord)
        {
            return alternatives.ToList();
        }

        foreach (var stem in DanishWords.Stems(word))
        {
            alternatives.Add(stem, 0.95);
        }

        var synonyms = Synonyms.For(DanishWords.KnownBase(word) ?? word);
        if (DanishWords.SplitCompound(word) is not { } parts)
        {
            alternatives.Add(synonyms, 1);
            return alternatives.ToList();
        }

        alternatives.Add(WithoutLooseParts(synonyms, parts.Head), 1);
        alternatives.Add(parts.Modifier + " " + parts.Head, 0.85);
        if (Halves(word) is { } halves)
        {
            alternatives.Add(halves.First, 1);
            alternatives.Add(halves.Last, 1);
        }

        return alternatives.ToList();
    }

    /// <summary>"Håndbog" is related to "medarbejderhåndbog", but any handbook is not what was asked for, so it is only a loose part.</summary>
    private static IEnumerable<SearchTerm> WithoutLooseParts(IReadOnlyList<SearchTerm> synonyms, string head)
    {
        var same = Synonyms.SameAs(head);
        return same.Any(DanishWords.SaysOnlyWhatPaper)
            ? synonyms.Select(term => same.Contains(term.Text) ? term with { Weight = Math.Min(term.Weight, LoosePart) } : term)
            : synonyms;
    }

    /// <summary>What each half of a compound is worth alone, with other words for it. A file with both is worth more than either.</summary>
    /// <param name="FirstSaysEnough">True when a file with only the first half may well be the answer.</param>
    internal sealed record CompoundHalves(IReadOnlyList<SearchTerm> First, IReadOnlyList<SearchTerm> Last, bool FirstSaysEnough);

    /// <summary>The two words of a phrase like "job description", or null when it is not two words that mean something.</summary>
    internal static CompoundHalves? WordsOf(string phrase) =>
        phrase.Split(' ') is [{ Length: > 2 } first, { Length: > 2 } last] && !FillerWords.Contains(first) && !FillerWords.Contains(last)
            ? new([.. Scale(WithEnglish(first, ExpandFully(first)), 0.5)], [.. Scale(WithEnglish(last, ExpandFully(last)), 0.5)], false)
            : null;

    /// <summary>Null when the word is not a compound, or is one that has synonyms of its own and needs no guessing.</summary>
    internal static CompoundHalves? Halves(string word)
    {
        if (word.Length > LongestWord || word.Contains(' ', StringComparison.Ordinal) ||
            (DanishWords.KnownBase(word) is { } known && Synonyms.For(known).Count > 0) ||
            DanishWords.SplitCompound(word) is not { } parts)
        {
            return null;
        }

        // A "pensionsaftale" is about pension, and "aftale" only says what kind of paper it is. But a "bilforsikring" is
        // about insurance, and the more of the word that is the last half, the more so.
        var (first, last) = DanishWords.SaysOnlyWhatPaper(parts.Head) ? (0.65, LoosePart) : (0.45, 0.4 + (0.4 * parts.Head.Length / word.Length));
        if (KindWords.IsPaperWord(parts.Head))
        {
            return new(Half(parts.Modifier, 0.8), [], true); // everything is a paper
        }

        // "Husorden" is related to "regler", but in "husordensreglement" that word belongs to the last half and counts once.
        var ofLast = Synonyms.SameAs(parts.Head);
        return new([.. Half(parts.Modifier, first).Where(term => !ofLast.Contains(term.Text))], Half(parts.Head, last), DanishWords.IsLoosePaper(parts.Head));

        static List<SearchTerm> Half(string word, double weight)
        {
            var alternatives = new Alternatives();
            alternatives.Add(word, weight);
            alternatives.Add(Synonyms.For(word), weight);
            return alternatives.ToList();
        }
    }

    /// <summary>A year, a month or a small number says which one of several files, not what the file is.</summary>
    private static bool NumberOrPeriod(string word, Alternatives alternatives)
    {
        if (word.Length <= 4 && word.All(char.IsAsciiDigit))
        {
            // A long number that is not a year is a name in itself: "faktura 1012".
            alternatives.Add(word, word.Length <= 2 ? NumberWeight : word.Length == 4 && word[..2] is "19" or "20" ? PeriodWeight : 1);
            return true;
        }

        if (Ordinals.TryGetValue(word, out var ordinal))
        {
            alternatives.Add(word, NumberWeight);
            alternatives.Add(ordinal, NumberWeight * 0.95);
            return true;
        }

        var names = TimeWords.MonthNames(word);
        if (names.Count == 0 || word is "jul" or "mar" or "sep")
        {
            return false;
        }

        alternatives.Add(word, PeriodWeight);
        foreach (var name in names.Where(name => name.Length > 3))
        {
            alternatives.Add(name, PeriodWeight * 0.95);
        }

        foreach (var name in names)
        {
            alternatives.Add(name, PeriodWeight * 0.8);
        }

        return true;
    }

    private static List<Token> Tokenize(string text)
    {
        var tokens = new List<Token>();
        foreach (Match match in Word().Matches(text))
        {
            var start = match.Index;
            var word = match.Value;
            var isExtension = false;
            if (match.Groups["ext"].Success)
            {
                isExtension = true;
                word = match.Groups["ext"].Value;
            }
            else if (start > 1 && text[start - 1] == '.' && !char.IsWhiteSpace(text[start - 2]) && text[start - 2] != QueryText.Barrier)
            {
                // The end of a file name, but not of "node.js".
                isExtension = word is not "js" && FileKinds.FromExtension(word) != FileKind.Other;
            }

            var apostrophe = word.IndexOfAny(['\'', '’', '´', '`']);
            var length = match.Length;
            var end = "";
            if (apostrophe > 0)
            {
                end = word[(apostrophe + 1)..];
                word = word[..apostrophe]; // pdf'er, cv'et
            }

            var between = tokens.Count == 0 ? "|" : text[tokens[^1].End..start];
            var near = between.All(c => char.IsWhiteSpace(c) || c == '-') || (between == ". " && char.IsAsciiDigit(tokens[^1].Text[0]));
            if (!isExtension && FolderIn(word) is { } folder)
            {
                tokens.Add(new Token(folder.Name, start, folder.Length, false, near)); // "spejdermappen" is mappen spejder
                tokens.Add(new Token("mappe", start + folder.Length, length - folder.Length, false, true));
                continue;
            }

            tokens.Add(new Token(word, start, length, isExtension, near) { AfterApostrophe = end });
        }

        return tokens;
    }

    /// <summary>What a folder is about when it is said in one word, and how many letters that is: "skattemappen" is on skat.</summary>
    private static (string Name, int Length)? FolderIn(string word)
    {
        var at = word.LastIndexOf("mappe", StringComparison.Ordinal);
        if (at < 3 || word[(at + 5)..] is not ("" or "n" or "r" or "rne") || KindWords.Find(word) is not null)
        {
            return null;
        }

        var first = word[..at];
        return (DanishWords.Modifier(first) ?? (first.Length > 4 && first.EndsWith('s') ? first[..^1] : first), at);
    }

    // ---- Quotes and places ----

    private static void TakeQuotes(ref string text, string question, MappedText mapped, List<TermGroup> groups)
    {
        foreach (Match match in Quoted().Matches(text))
        {
            var inner = match.Groups["q"];
            var phrase = string.Join(' ', TextNormalizer.Words(inner.Value));
            if (phrase.Length > 0)
            {
                // The engine takes a label in quotes to mean exactly these words in this order.
                groups.Add(new TermGroup($"\"{Original(question, mapped, inner.Index, inner.Length).Trim()}\"", [new SearchTerm(phrase)]));
            }

            text = QueryText.Blank(text, match.Index, match.Length);
        }
    }

    private static string? TakeQuotedFolder(ref string text, string question, MappedText mapped)
    {
        var match = QuotedFolder().Match(text);
        if (!match.Success)
        {
            return null;
        }

        var inner = match.Groups["q"];
        text = QueryText.Blank(text, match.Index, match.Length);
        var name = Original(question, mapped, inner.Index, inner.Length).Trim();
        return name.Length > 0 ? name : null;
    }

    private static string? TakeFolder(ref string text, string question, MappedText mapped)
    {
        if (KnownPlace().Match(text) is { Success: true } known)
        {
            text = QueryText.Blank(text, known.Index, known.Length);
            return known.Groups["p"].Value switch
            {
                "github" => "GitHub",
                "onedrive" => "OneDrive",
                "skrivebordet" or "skrivebord" or "desktop" => Say("Skrivebord", "Desktop"),
                "dokumenter" or "documents" => Say("Dokumenter", "Documents"),
                "billeder" or "pictures" => Say("Billeder", "Pictures"),
                "musik" or "music" => Say("Musik", "Music"),
                "videoer" or "videos" => Say("Videoer", "Videos"),
                _ => "Downloads",
            };
        }

        if (FolderAfter().Match(text) is { Success: true } after)
        {
            var name = after.Groups["f"];
            if (!FillerWords.Contains(name.Value))
            {
                // More words belong to the name when they are written like one: "i mappen Fjordby Cykler", "i mappen 3. semester".
                var end = name.Index + name.Length;
                while (NextWord().Match(text, end) is { Success: true } next &&
                    !FillerWords.Contains(next.Groups["w"].Value) &&
                    (char.IsAsciiDigit(name.Value[0]) ? end == name.Index + name.Length : IsCapital(question, mapped, next.Groups["w"].Index)))
                {
                    end = next.Index + next.Length;
                }

                text = QueryText.Blank(text, after.Index, end - after.Index);
                return Original(question, mapped, name.Index, end - name.Index);
            }
        }

        if (FolderBefore().Match(text) is { Success: true } before && !FillerWords.Contains(before.Groups["f"].Value))
        {
            var name = before.Groups["f"];
            text = QueryText.Blank(text, before.Index, before.Length);
            return Original(question, mapped, name.Index, name.Length);
        }

        if (FolderInOne().Match(text) is { Success: true } inOne && FolderIn(inOne.Groups["w"].Value) is { } folder)
        {
            text = QueryText.Blank(text, inOne.Index, inOne.Length);
            var written = Original(question, mapped, inOne.Groups["w"].Index, folder.Length);
            return TextNormalizer.Normalize(written) == folder.Name ? written : folder.Name;
        }

        return null;
    }

    private static bool IsCapital(string question, MappedText mapped, int index)
    {
        var span = mapped.ToOriginal(index, 1);
        return span.Length > 0 && char.IsUpper(question[span.Start]);
    }

    private static string Original(string question, MappedText mapped, int start, int length)
    {
        var span = mapped.ToOriginal(start, length);
        return question.Substring(span.Start, span.Length);
    }

    private DateTime? ToUtc(DateTime? local)
    {
        if (local is not { } time)
        {
            return null;
        }

        time = DateTime.SpecifyKind(time, DateTimeKind.Unspecified);
        return TimeZoneInfo.ConvertTimeToUtc(_zone.IsInvalidTime(time) ? time.AddHours(1) : time, _zone);
    }

    private static List<TermGroup> Distinct(List<TermGroup> groups) =>
        [.. groups.DistinctBy(group => group.Alternatives[0].Text)];

    /// <summary>Keeps the highest weight for each word, and the order they came in.</summary>
    private sealed class Alternatives
    {
        private readonly List<SearchTerm> _terms = [];

        public void Add(string text, double weight)
        {
            var at = _terms.FindIndex(term => term.Text == text);
            if (at < 0)
            {
                _terms.Add(new SearchTerm(text, weight));
            }
            else if (_terms[at].Weight < weight)
            {
                _terms[at] = _terms[at] with { Weight = weight };
            }
        }

        public void Add(IEnumerable<SearchTerm> terms, double factor)
        {
            foreach (var term in terms)
            {
                Add(term.Text, term.Weight * factor);
            }
        }

        public List<SearchTerm> ToList() => _terms;
    }

    private const string Owner = "(?:(?:min|mit|mine|my|the|den|denne|this) )*";

    [GeneratedRegex(@"(?<![\p{L}\p{N}.)])\*?\.(?<ext>[a-z0-9]{1,10})(?![\p{L}\p{N}])|[\p{L}\p{N}]+(?:\+\+|#)?(?:['’´`]\p{L}+)?", RegexOptions.CultureInvariant)]
    private static partial Regex Word();

    [GeneratedRegex("[\"“”„»«](?<q>[^\"“”„»«]*)[\"“”„»«]", RegexOptions.CultureInvariant)]
    private static partial Regex Quoted();

    [GeneratedRegex(@"\b(?:(?:i|fra|under|in|from|inside) )?" + Owner + "(?:mappen|mappe|folderen|folder) (?:med navnet |der hedder |kaldet |called |named )?[\"“”„»«](?<q>[^\"“”„»«]*)[\"“”„»«]", RegexOptions.CultureInvariant)]
    private static partial Regex QuotedFolder();

    [GeneratedRegex(@"\b(?:i|fra|under|in|from|inside|(?:indhold(?:et)?|contents?) (?:af|i|of)) " + Owner + @"(?:mappen|mappe|folderen|folder) (?:med navnet |der hedder |kaldet |called |named )?(?<f>[\p{L}\p{N}#+_-]+)\.?", RegexOptions.CultureInvariant)]
    private static partial Regex FolderAfter();

    [GeneratedRegex(@"\b(?:i|fra|paa|under|in|from|inside|(?:indhold(?:et)?|contents?) (?:af|i|of)) " + Owner + @"(?<f>[\p{L}\p{N}#+_]+)[ -](?:mappen|folderen|folder)\b", RegexOptions.CultureInvariant)]
    private static partial Regex FolderBefore();

    [GeneratedRegex(@"\b(?:(?:i|fra|paa|in|from|on|under) " + Owner + "(?:(?:mappen|the folder) )?(?<p>downloads|download|overfoersler|skrivebordet|skrivebord|desktop|github|onedrive)(?:[ -](?:mappen|folder|folderen))?|(?:i|in) " + Owner + "(?:(?:mappen|the folder) )?(?<p>dokumenter|documents|billeder|pictures|musik|music|videoer|videos)(?:[ -](?:mappen|folder|folderen))?)" + @"(?![\w-])", RegexOptions.CultureInvariant)]
    private static partial Regex KnownPlace();

    [GeneratedRegex(@"\b(?:i|fra|paa|under|in|from|inside) " + Owner + @"(?<w>\p{L}{3,}mappen)\b", RegexOptions.CultureInvariant)]
    private static partial Regex FolderInOne();

    [GeneratedRegex(@"^\W*(?:hvor (?:er|ligger|laa|har jeg|gemmer jeg|finder jeg|lagde jeg)(?: jeg)? (?:gemt |lagt |lige |nu )*(?:alle|mine|vores)|where (?:are|(?:did|do|have) (?:i|we) (?:been )?(?:put|putting|save|saved|saving|keep|keeping|kept|have|store|stored) (?:all|everything|my|our|(?=(?:the )?\p{L}+s\b))))\b", RegexOptions.CultureInvariant)]
    private static partial Regex WhereAll();

    [GeneratedRegex(@"\b(?:hentede|hentet|downloadede|downloadet|downloaded)\b", RegexOptions.CultureInvariant)]
    private static partial Regex Downloaded();

    [GeneratedRegex(@"\G[. ]+(?<w>[\p{L}\p{N}]+)", RegexOptions.CultureInvariant)]
    private static partial Regex NextWord();
}
