using System.Buffers;
using Stifinder.Core.Model;
using Stifinder.Core.Text;

namespace Stifinder.Core.Search;

internal readonly record struct Ranked(int Entry, double Score, long SortKey, bool Relaxed);

/// <summary>One search: finds the evidence for each word, weighs it, and puts the files in order.</summary>
internal sealed class Ranking : IDisposable
{
    // How much a match counts by where it is. In the name is 1.
    private const double InFolder = 0.62;
    private const double FolderFade = 0.9; // for each level further up
    private const double InText = 0.48;
    private const double InTextRange = 0.12; // from the worst to the best hit in the text
    private const int MostLookups = 2; // for words like a misspelled one, which take a moment each
    private const double NamedPeriod = 1.15; // "Sommerferie 2026" for the summer, against other files from those months
    private const double LaterYear = 0.6; // the right season, but perhaps of another year
    private const double AnyFolder = 0.6; // may be a project, when that is what was asked for
    private const double InFiles = 0.8; // for a folder where all files fit
    private const double FewestInFolder = 0.12; // the share of the files that must fit
    private const double DateFits = 0.45; // the file is from the year or month asked for
    private const double NameDateFits = 0.9; // the name says it in numbers
    private const double OtherYear = 0.3; // the right month, but not the one closest to now
    private const double OtherYearInName = 0.45; // and the name has the word for it

    /// <summary>For having both halves of a compound, on top of what each is worth, and the most that can be.</summary>
    private const double BothHalves = 0.1;
    private const double MostForHalves = 0.92;

    /// <summary>
    /// For a name with every word that was asked for, and less for one with most of them. "Ansøgning til studievejleder" is the application, and not the advert
    /// that is called studievejleder and tells how to apply, however common the word "ansøgning" is.
    /// </summary>
    private const double AllInName = 0.15;

    /// <summary>For a name with all the words in the order they were asked, as in "Kontrakt Nordlys" for "min kontrakt fra Nordlys".</summary>
    private const double InOrder = 0.035;

    /// <summary>For a name with nothing beside what was asked for, and less the more there is. With several words asked it says more, for then few names have them all.</summary>
    private const double NothingElse = 0.12;
    private const double NothingElseWithAll = 0.2;

    /// <summary>For a new file. Half as much when the name has all of several words, where the name says more than the date.</summary>
    private const double New = 0.06;

    /// <summary>More than the best a file can get, so two that both have everything still differ.</summary>
    private const double Scale = 3.2;

    private const double MissingPower = 1.5;
    private const double GoodMatch = 0.75; // of the best score, to be sorted by date among the best
    private const double NoMatch = 0.0001;

    /// <summary>How long a word must be, and how many names may have it, to be the name of the file more or less.</summary>
    private const int KeyLength = 10;
    private const int FewNames = 5; // and one more for every thousand files
    private const double Excused = 0.5; // a word the file may do without

    private const double SureName = 0.9; // for a file that is shown although it is not from the time that was asked for
    private const double OnlyRelated = 0.6; // for how sure a hit is, when the name has no more than that

    private readonly NameIndex _names;
    private readonly IFileIndex _index;
    private readonly DateTime _now;
    private readonly CancellationToken _cancellationToken;
    private readonly int _count;
    private readonly List<Evidence> _evidence = [];
    private SearchQuery _query;
    private bool[]? _allowedFolders;
    private SaysPeriod[]? _periodInNames;
    private int _lookups;
    private bool _wantsCode;
    private bool _asksForProject;
    private bool _asksForOld;
    private Evidence? _key;
    private long[]? _folderSizes;

    public Ranking(NameIndex names, IFileIndex index, SearchQuery query, DateTime now, CancellationToken cancellationToken)
    {
        _names = names;
        _index = index;
        _query = query;
        _now = now;
        _cancellationToken = cancellationToken;
        _count = names.Entries.Count;
    }

    /// <summary>What was found for one group: a value for each entry and each folder, already weighed.</summary>
    private sealed class Evidence(TermGroup group, int entries, int folders)
    {
        public TermGroup Group { get; } = group;

        public List<SearchTerm> Terms { get; } = [.. group.Alternatives];

        public float[] Name { get; } = Rent(entries);

        public float[] Text { get; } = Rent(entries);

        public float[] Folder { get; } = Rent(folders);

        /// <summary>What <see cref="Name"/> was before any other words than the one that was typed. Only kept when files are put in order by date or size.</summary>
        public float[]? Written { get; private set; }

        public double TopWeight { get; } = group.Alternatives.Count == 0 ? 0 : group.Alternatives.Max(term => term.Weight);

        public bool IsPhrase { get; } = group.Label.StartsWith('"');

        public bool IsOrigin => Group.IsOrigin;

        public bool IsDemand => TopWeight >= SoftWords.Demand;

        /// <summary>For each entry what it is worth to have both halves of a compound, when the word is one.</summary>
        public float[]? Both { get; private set; }

        /// <summary>The entries that only have the first half of a compound, where that half says too little alone.</summary>
        public HashSet<int>? OnlyFirst { get; set; }

        public short Year { get; set; }

        public byte Month { get; set; }

        /// <summary>How much the group counts: rare words more than common ones. 0 when it is nowhere.</summary>
        public double Weight { get; set; }

        public HashSet<string> Mistakes { get; } = new(StringComparer.Ordinal);

        /// <summary>The words in names that are what was asked for, and not just related to it.</summary>
        public HashSet<int> Words { get; } = [];

        public void KeepWritten(int entries)
        {
            Written = Rent(entries);
            Name.AsSpan(0, entries).CopyTo(Written);
        }

        public float[] AddBoth() => Both ??= Rent(entries);

        public void Return()
        {
            foreach (var array in (float[]?[])[Name, Text, Folder, Both, Written])
            {
                if (array is not null)
                {
                    ArrayPool<float>.Shared.Return(array);
                }
            }
        }

        private static float[] Rent(int length)
        {
            var array = ArrayPool<float>.Shared.Rent(Math.Max(1, length));
            Array.Clear(array, 0, length);
            return array;
        }
    }

    public void Dispose()
    {
        foreach (var evidence in _evidence)
        {
            evidence.Return();
        }

        _evidence.Clear();
    }

    /// <summary>The question as it was answered.</summary>
    public SearchQuery Query => _query;

    /// <returns>The best files in order, at most <paramref name="limit"/>, and how many there were in all.</returns>
    public (List<Ranked> Best, int Total) Run(int limit)
    {
        var groups = _query.Groups.ToList();
        if (_query.FolderHint is { } hint)
        {
            _allowedFolders = FindFolder(hint);
            if (_allowedFolders is null && string.Join(' ', TextNormalizer.Words(hint)) is { Length: > 0 } words)
            {
                groups.Add(new TermGroup(hint, QueryParser.Expand(words))); // no such folder, so it is a word like the others
            }
        }

        _periodInNames = _query.PeriodNames.Count > 0 && (_query.FromUtc is not null || _query.ToUtc is not null) ? FindPeriodNames() : null;
        _wantsCode = _query.Kinds.Contains(FileKind.Code) ||
            _query.Extensions.Any(extension => FileKinds.FromExtension(extension) == FileKind.Code) ||
            groups.Any(group => group.Alternatives.Any(term => term.Text.StartsWith('.') && FileKinds.FromExtension(term.Text) == FileKind.Code));

        if (groups.Count == 0)
        {
            return RankByFilters(limit);
        }

        _asksForOld = groups.Exists(group => SoftWords.AsksForOld(group.Alternatives.Count > 0 ? group.Alternatives[0].Text : ""));
        _asksForProject = groups.Exists(group => group.IsProject);
        foreach (var group in groups)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            _evidence.Add(Find(group));
        }

        // "Filer jeg har ændret i dag" is all of them from today, unless one is called something with "ændret".
        if ((_query.HasFilters || _query.Sort != SortOrder.Relevance) &&
            groups.TrueForAll(group => SoftWords.IsAction(group.Alternatives[0].Text)) &&
            !Enumerable.Range(0, _count).Any(i => _evidence.Exists(evidence => HasWholeWord(evidence, i)) && Fit(i) > 0))
        {
            Dispose();
            _query = _query with { Groups = [] };
            return RankByFilters(limit);
        }

        var ranked = RankByWords(limit, relaxed: false);
        if (ranked.Total == 0)
        {
            return _query.HasFilters ? RankByWords(limit, relaxed: true) : ranked;
        }

        // When nothing from that time is much like it, a file with the name from another time is a better guess.
        var hasPeriod = _query.FromUtc is not null || _query.ToUtc is not null;
        if (hasPeriod && _allowedFolders is null && _query.Sort == SortOrder.Relevance && HowWell(ranked.Best[0]) < SearchResult.LowestFit &&
            RankByWords(limit, relaxed: true) is var others && HowWell(others.Best[0] with { Relaxed = false }) >= SureName)
        {
            return others;
        }

        return ranked;
    }

    // ---- Evidence ----

    private Evidence Find(TermGroup group)
    {
        var evidence = new Evidence(group, _count, _names.Folders.Length);
        var typed = group.Alternatives[0].Text;
        var halves = evidence.IsPhrase ? null : QueryParser.Halves(typed);
        var inHalves = halves is null ? [] : halves.First.Concat(halves.Last).Select(term => term.Text).ToHashSet(StringComparer.Ordinal);
        var whole = halves is null ? group.Alternatives : [.. group.Alternatives.Where(term => term.Text == typed || !inHalves.Contains(term.Text))];
        var bestAsWritten = 0.0;
        var keepWritten = _query.Sort != SortOrder.Relevance;
        foreach (var term in whole)
        {
            if (keepWritten && term.Weight < 0.95 * whole[0].Weight)
            {
                FindLostLetters(evidence, [.. whole.TakeWhile(other => other != term)]);
                evidence.KeepWritten(_count);
                keepWritten = false;
            }

            var best = FindInNames(evidence, term, typed);
            if (term.Weight >= 0.85)
            {
                bestAsWritten = Math.Max(bestAsWritten, best);
            }
        }

        if (!evidence.IsPhrase)
        {
            FindLostLetters(evidence, whole);
        }

        if (keepWritten)
        {
            evidence.KeepWritten(_count);
        }

        var foundInText = FindInText(evidence, whole);
        if (bestAsWritten < WordMatch.Inside && !foundInText && !evidence.IsPhrase)
        {
            FindMistakes(evidence, group);
        }

        if (halves is not null)
        {
            FindHalves(evidence, halves, group.Alternatives[0].Weight);
        }

        FindPeriod(evidence, typed);
        if (group.IsProject)
        {
            FindProjects(evidence);
        }
        else if (_asksForProject)
        {
            FindProjectsIn(evidence, [.. group.Alternatives.Where(term => term.Text.StartsWith('.')).Select(term => term.Text[1..])]);
        }

        if (_query.Kinds.Contains(FileKind.Folder))
        {
            FindInFolders(evidence);
        }

        SpreadToSubfolders(evidence.Folder);
        evidence.Weight = Rarity(evidence, halves is not null) * evidence.TopWeight;
        return evidence;
    }

    /// <summary>
    /// Looks for each half of a compound by itself. The halves may be in different places: "studiepapirer" are the papers
    /// in the folder Studie, and a "skoleaftale" may be called "Aftale" and have the school in the text.
    /// </summary>
    private void FindHalves(Evidence evidence, QueryParser.CompoundHalves halves, double weight)
    {
        var first = FindHalf(halves.First);
        var last = halves.Last.Count == 0 ? null : FindHalf(halves.Last);
        evidence.OnlyFirst = halves.FirstSaysEnough ? null : [];
        for (var i = 0; i < _count; i++)
        {
            var one = Best(first, i);
            var other = last is null ? 0 : Best(last, i);
            if (one > 0 && other <= 0 && one >= Best(evidence, i))
            {
                evidence.OnlyFirst?.Add(i);
            }

            if (one > 0 && other > 0)
            {
                evidence.AddBoth()[i] = (float)Math.Min(MostForHalves * weight, one + other + (BothHalves * weight));
            }
        }

        Join(first);
        if (last is not null)
        {
            Join(last);
        }

        Evidence FindHalf(IReadOnlyList<SearchTerm> terms)
        {
            var half = new Evidence(new TermGroup("", [.. terms.Select(term => term with { Weight = term.Weight * weight })]), _count, _names.Folders.Length);
            foreach (var term in half.Terms)
            {
                FindInNames(half, term, term.Text);
            }

            FindInText(half, half.Terms);
            SpreadToSubfolders(half.Folder);
            return half;
        }

        double Best(Evidence half, int entry) =>
            Math.Max(half.Name[entry], Math.Max(half.Text[entry], half.Folder[_names.FolderOf[entry]] * InFolder));

        void Join(Evidence half)
        {
            Raise(evidence.Name, half.Name, _count);
            Raise(evidence.Text, half.Text, _count);
            Raise(evidence.Folder, half.Folder, _names.Folders.Length);
            half.Return();
        }

        static void Raise(float[] values, float[] others, int length)
        {
            for (var i = 0; i < length; i++)
            {
                values[i] = Math.Max(values[i], others[i]);
            }
        }
    }

    /// <summary>Marks the names and folders that have the term, and returns how well the best one fits.</summary>
    private double FindInNames(Evidence evidence, SearchTerm term, string typed)
    {
        if (term.Text.StartsWith('.'))
        {
            FindExtension(evidence, term);
            return 0;
        }

        if (term.Text.Contains(' ', StringComparison.Ordinal))
        {
            return FindPhraseInNames(evidence, term);
        }

        // "server" may be cut down to "serv", which must not lead to "service". But "sort" for "sortering" is a word.
        var isShortStem = term.Text.Length < 5 && term.Text.Length < typed.Length && typed.StartsWith(term.Text, StringComparison.Ordinal) && !DanishWords.IsKnown(term.Text);
        var isShort = term.Text.Length < 5 && !typed.StartsWith(term.Text, StringComparison.Ordinal);
        var best = 0.0;
        foreach (var (word, quality) in FindWords(term.Text, isShortStem))
        {
            if (isShort && quality < WordMatch.Exact && IsAnotherWord(term.Text, _names.Word(word).ToString()))
            {
                continue;
            }

            best = Math.Max(best, quality);
            Mark(evidence, word, quality * term.Weight);
        }

        return best > 0 || term.Text != typed ? best : FindOwner(evidence, term);
    }

    /// <summary>"Idas papirer" are in the folder "Ida". Longer names are cut down with the other words, but there three letters are too few.</summary>
    private double FindOwner(Evidence evidence, SearchTerm term)
    {
        if (term.Text.Length != 4 || term.Text[^1] != 's' || DanishWords.IsKnown(term.Text))
        {
            return 0;
        }

        var owner = term.Text[..^1];
        var best = 0.0;
        _names.FindContaining(owner, (word, at) =>
        {
            if (at == 0 && _names.Word(word).Length == owner.Length)
            {
                Mark(evidence, word, WordMatch.Inflected * term.Weight);
                best = WordMatch.Inflected;
            }
        });
        return best;
    }

    /// <summary>"Bill" is also a faktura, but it has nothing to do with "billeder", and "rent" not with "rente". A "skattekort" is about skat.</summary>
    private static bool IsAnotherWord(string term, string word) =>
        DanishWords.KnownBase(word) is { } known && known != term && DanishWords.SplitCompound(known) is var parts && parts?.Modifier != term && parts?.Head != term;

    private void Mark(Evidence evidence, int word, double value)
    {
        if (value > Synonyms.Related * evidence.TopWeight)
        {
            evidence.Words.Add(word);
        }

        foreach (var entry in _names.EntriesWith(word))
        {
            evidence.Name[entry] = Math.Max(evidence.Name[entry], (float)value);
        }

        foreach (var folder in _names.FoldersWith(word))
        {
            evidence.Folder[folder] = Math.Max(evidence.Folder[folder], (float)value);
        }
    }

    private Dictionary<int, double> FindWords(string term, bool wholeOnly)
    {
        var words = new Dictionary<int, double>();
        _names.FindContaining(term, (word, at) => Add(word, WordMatch.Quality(term, _names.Word(word), at, wholeOnly)));
        if (DanishWords.Contracted(term) is { } contracted)
        {
            _names.FindContaining(contracted, (word, at) =>
            {
                var rest = _names.Word(word)[(at + contracted.Length)..];
                if (!rest.IsEmpty && rest[0] == 'e' && DanishWords.IsInflection(contracted, rest))
                {
                    Add(word, at == 0 ? WordMatch.Inflected : WordMatch.End);
                }
            });
        }

        return words;

        void Add(int word, double quality)
        {
            if (quality > words.GetValueOrDefault(word))
            {
                words[word] = quality;
            }
        }
    }

    /// <summary>All words of the phrase in one name, in any order. In quotes they must also stand together.</summary>
    private double FindPhraseInNames(Evidence evidence, SearchTerm term)
    {
        Dictionary<int, double>? entries = null;
        Dictionary<int, double>? folders = null;
        foreach (var part in term.Text.Split(' '))
        {
            var found = FindWords(part, wholeOnly: evidence.IsPhrase || part.Length < 4);
            entries = Meet(entries, found, word => _names.EntriesWith(word));
            folders = Meet(folders, found, word => _names.FoldersWith(word));
        }

        var best = 0.0;
        foreach (var (entry, quality) in entries!)
        {
            if (!evidence.IsPhrase || HasPhrase(_names.Entries[entry].Name, term.Text))
            {
                evidence.Name[entry] = Math.Max(evidence.Name[entry], (float)(quality * term.Weight));
                best = Math.Max(best, quality);
            }
        }

        foreach (var (folder, quality) in folders!)
        {
            if (!evidence.IsPhrase || HasPhrase(_names.Folders[folder].Name, term.Text))
            {
                evidence.Folder[folder] = Math.Max(evidence.Folder[folder], (float)(quality * term.Weight));
                best = Math.Max(best, quality);
            }
        }

        return best;

        static Dictionary<int, double> Meet(Dictionary<int, double>? before, Dictionary<int, double> words, Func<int, ReadOnlySpan<int>> itemsWith)
        {
            var both = new Dictionary<int, double>();
            foreach (var (word, quality) in words)
            {
                foreach (var item in itemsWith(word))
                {
                    var value = before is null ? quality : Math.Min(quality, before.GetValueOrDefault(item));
                    if (value > both.GetValueOrDefault(item))
                    {
                        both[item] = value;
                    }
                }
            }

            return both;
        }

        static bool HasPhrase(string name, string phrase) =>
            $" {string.Join(' ', TextNormalizer.Words(name))} ".Contains($" {phrase} ", StringComparison.Ordinal);
    }

    private void FindExtension(Evidence evidence, SearchTerm term)
    {
        var extension = term.Text[1..];
        for (var i = 0; i < _count; i++)
        {
            if (_names.Entries[i].Extension == extension)
            {
                evidence.Name[i] = Math.Max(evidence.Name[i], (float)term.Weight);
            }
        }
    }

    /// <summary>
    /// A name from a download may be "Medarbejderhndbog". That is the word itself and not a typing mistake, so it is looked
    /// for even when other files have the word in their text.
    /// </summary>
    private void FindLostLetters(Evidence evidence, IReadOnlyList<SearchTerm> alternatives)
    {
        var shown = new HashSet<string>(StringComparer.Ordinal);
        foreach (var term in alternatives)
        {
            if (term.Weight < evidence.TopWeight * 0.85 || LostLetters.For(term.Text) is not { } word)
            {
                continue;
            }

            var entries = new HashSet<int>(_names.BrokenNames);
            var folders = new HashSet<int>(_names.BrokenFolders);
            word.Find(
                _names,
                (id, quality) =>
                {
                    Mark(evidence, id, quality * term.Weight);
                    Show(_names.Word(id).ToString(), term);
                },
                id =>
                {
                    entries.UnionWith(_names.EntriesWith(id).ToArray());
                    folders.UnionWith(_names.FoldersWith(id).ToArray());
                });
            foreach (var entry in entries)
            {
                Raise(evidence.Name, entry, _names.Entries[entry].Name, word, term);
            }

            foreach (var folder in folders)
            {
                Raise(evidence.Folder, folder, _names.Folders[folder].Name, word, term);
            }
        }

        void Raise(float[] values, int at, string name, LostLetters word, SearchTerm term)
        {
            if (word.In(TextNormalizer.Normalize(name), out var found) * term.Weight is > 0 and var value && value > values[at])
            {
                values[at] = (float)value;
                Show(found, term);
            }
        }

        // The letters that are left are marked in the name.
        void Show(string found, SearchTerm term)
        {
            if (shown.Add(found))
            {
                evidence.Terms.Add(new SearchTerm(found, term.Weight));
            }
        }
    }

    /// <returns>True when the word as it was written, or one that means the same, is in a text.</returns>
    private bool FindInText(Evidence evidence, IReadOnlyList<SearchTerm> alternatives)
    {
        // At most three questions to the index instead of one for each word: the word as it was written, other words for
        // the same, and the looser ways to say it. The first is kept apart, as "rent" for "husleje" also finds "renten".
        var words = alternatives.Where(term => !term.Text.StartsWith('.') && (term.Text.Length > 1 || term.Weight >= 1)).ToList();
        if (words.Count == 0 || (evidence.TopWeight < SoftWords.Demand && words[0].Text.Length < 4))
        {
            return false; // "3" is in every text
        }

        var written = evidence.TopWeight * 0.95;
        var same = evidence.TopWeight * 0.85;
        var strong = Ask([.. words.Where(term => term.Weight >= written)]);
        strong |= Ask([.. words.Where(term => term.Weight < written && term.Weight >= same).Select(term => term with { Weight = written })]);
        Ask([.. words.Where(term => term.Weight < same)]);
        return strong;

        bool Ask(SearchTerm[] terms)
        {
            if (terms.Length == 0)
            {
                return false;
            }

            _cancellationToken.ThrowIfCancellationRequested();
            var weight = terms.Max(term => term.Weight);
            var hits = _index.SearchContent([.. terms.Select(term => term.Text)]);
            foreach (var (id, score) in hits)
            {
                if (_names.ById.TryGetValue(id, out var entry))
                {
                    evidence.Text[entry] = Math.Max(evidence.Text[entry], (float)((InText + (InTextRange * score)) * weight));
                }
            }

            return hits.Count > 0;
        }
    }

    /// <summary>
    /// Nothing is called what the user wrote, so it may be a typing mistake. The closest words in the names and among
    /// the words the search knows are tried instead, and their synonyms with them.
    /// </summary>
    private void FindMistakes(Evidence evidence, TermGroup group)
    {
        var written = group.Alternatives.TakeWhile(term => term.Weight >= 0.9).Select(term => term.Text).ToList();
        if (written.Count == 0 || written.Any(DanishWords.IsKnown) || (DanishWords.SplitCompound(written[0]) is { } parts && DanishWords.IsKnown(parts.Modifier)))
        {
            return; // spelled right, there just is no such file
        }

        var misspelled = written.Find(CloseWords.CanBeMisspelled);
        if (misspelled is null)
        {
            return;
        }

        var close = new CloseWords(misspelled, CloseWords.Allowed(misspelled));
        for (var word = 0; word < _names.WordCount; word++)
        {
            close.Try(_names.Word(word));
        }

        foreach (var word in DanishWords.AllKnown)
        {
            close.Try(word);
        }

        if (!Correct(close) && _lookups++ < MostLookups)
        {
            // A name of a person or a place may only be in a text, and then the index knows how it is spelled.
            var inTexts = new CloseWords(misspelled, CloseWords.Allowed(misspelled));
            foreach (var word in _index.SimilarWords(misspelled, CloseWords.Allowed(misspelled)))
            {
                inTexts.Try(word);
            }

            Correct(inTexts);
        }

        bool Correct(CloseWords words)
        {
            var factor = words.Mistakes <= 1 ? 0.8 : 0.65;
            var added = new List<SearchTerm>();
            foreach (var word in words.Found.Take(6))
            {
                evidence.Mistakes.Add(word);
                added.AddRange(QueryParser.Expand(word).Select(term => term with { Weight = term.Weight * factor }));
            }

            var best = 0.0;
            foreach (var term in added)
            {
                best = Math.Max(best, FindInNames(evidence, term, term.Text));
            }

            evidence.Terms.AddRange(added);
            return FindInText(evidence, added) || best > 0;
        }
    }

    /// <summary>
    /// A folder with code in it is what "mit bogklub projekt" is about, and it need not have the word in its name. Any other
    /// folder may be a project too.
    /// </summary>
    private void FindProjects(Evidence evidence)
    {
        for (var i = 0; i < _count; i++)
        {
            if (_names.Entries[i].IsFolder && _names.FolderAt(_names.Entries[i].Path) is >= 0 and var at)
            {
                var value = _names.Folders[at].IsProject ? WordMatch.Inflected : AnyFolder;
                evidence.Name[i] = Math.Max(evidence.Name[i], (float)(value * evidence.TopWeight));
            }
        }
    }

    /// <summary>"Mit java projekt" is a project where most of the code is Java, and not one of the folders in it called "java".</summary>
    private void FindProjectsIn(Evidence evidence, HashSet<string> extensions)
    {
        if (extensions.Count == 0)
        {
            return;
        }

        var code = new int[_names.Folders.Length];
        var inLanguage = new int[_names.Folders.Length];
        for (var i = 0; i < _count; i++)
        {
            var entry = _names.Entries[i];
            if (extensions.Contains(entry.Extension))
            {
                inLanguage[_names.FolderOf[i]]++;
            }

            code[_names.FolderOf[i]] += entry.Kind == FileKind.Code ? 1 : 0;
        }

        for (var i = code.Length - 1; i > 0; i--)
        {
            if (_names.Folders[i].Parent is >= 0 and var parent)
            {
                code[parent] += code[i];
                inLanguage[parent] += inLanguage[i];
            }
        }

        for (var i = 0; i < _count; i++)
        {
            if (_names.Entries[i].IsFolder && _names.FolderAt(_names.Entries[i].Path) is >= 0 and var at &&
                _names.Folders[at].IsProject && inLanguage[at] > 0 && inLanguage[at] * 2 >= code[at])
            {
                evidence.Name[i] = Math.Max(evidence.Name[i], (float)evidence.TopWeight);
            }
        }
    }

    /// <summary>
    /// "Mappen med mine lønsedler" is the folder they lie in, whatever it is called. The more of its files that fit, the
    /// better. One file in a folder of its own is not much to go by, and a folder with everything has a little of it all.
    /// </summary>
    private void FindInFolders(Evidence evidence)
    {
        var fits = new double[_names.Folders.Length];
        for (var i = 0; i < _count; i++)
        {
            var match = Math.Max(evidence.Name[i], evidence.Text[i]) / evidence.TopWeight;
            fits[_names.FolderOf[i]] += !_names.Entries[i].IsFolder && match >= InText ? 1 : 0;
        }

        for (var i = fits.Length - 1; i > 0; i--)
        {
            if (_names.Folders[i].Parent >= 0)
            {
                fits[_names.Folders[i].Parent] += fits[i];
            }
        }

        for (var i = 0; i < _count; i++)
        {
            if (_names.Entries[i].IsFolder && _names.FolderAt(_names.Entries[i].Path) is >= 0 and var at &&
                fits[at] / (_names.Folders[at].EntryCount + 1) is >= FewestInFolder and var share)
            {
                evidence.Text[i] = Math.Max(evidence.Text[i], (float)(InFiles * Math.Sqrt(share) * evidence.TopWeight));
            }
        }
    }

    /// <summary>For "2025" and "oktober": files from that time, and names that say it in numbers.</summary>
    private void FindPeriod(Evidence evidence, string typed)
    {
        if (evidence.IsDemand)
        {
            return;
        }

        if (IsYear(typed))
        {
            evidence.Year = short.Parse(typed, System.Globalization.CultureInfo.InvariantCulture);
        }
        else
        {
            evidence.Month = (byte)TimeWords.MonthNumber(typed);
        }

        if (evidence.Year == 0 && evidence.Month == 0)
        {
            return;
        }

        // With a year in the question it is clear which one is meant: "eksamen januar 2025". The newest one from a December
        // is the last there was, and not the one next month.
        var hasYear = _query.Groups.Any(group => IsYear(group.Alternatives[0].Text));
        for (var i = 0; i < _count; i++)
        {
            var date = _names.Documents[i].Date;
            var modified = _names.Entries[i].ModifiedUtc;
            var said = evidence.Year > 0 ? date.Year == evidence.Year : date.Month == evidence.Month;
            var other = evidence.Year > 0 ? date.Year > 0 : date.Month > 0;
            var fits = evidence.Year > 0 ? modified.Year == evidence.Year : modified.Month == evidence.Month;
            if (evidence.Month > 0 && !hasYear && _query.Sort == SortOrder.Relevance && !IsClosest(evidence.Month, said ? date.Year : 0, modified))
            {
                // It is about that month, but another year.
                var written = evidence.Name[i] >= (float)(WordMatch.Inflected * evidence.TopWeight);
                evidence.Name[i] = said ? (float)((written ? OtherYearInName : OtherYear) * evidence.TopWeight) : evidence.Name[i];
                evidence.Text[i] *= (float)OtherYear;
                continue;
            }

            var value = said ? NameDateFits : fits && !other ? DateFits : 0;
            evidence.Name[i] = Math.Max(evidence.Name[i], (float)(value * evidence.TopWeight));
        }
    }

    private static bool IsYear(string word) => word.Length == 4 && int.TryParse(word, out var year) && year is >= 1990 and <= 2099;

    /// <summary>
    /// In November "december" is the one next month and "oktober" the one last month, not those of the year before. A file
    /// that does not say the year is about the one closest to when it was saved.
    /// </summary>
    private bool IsClosest(int month, int year, DateTime modified)
    {
        var asked = Closest(month, _now);
        return (year > 0 ? (year * 12) + month : Closest(month, modified)) == asked;

        static int Closest(int month, DateTime time)
        {
            var now = (time.Year * 12) + time.Month;
            var inYear = (time.Year * 12) + month;
            return inYear - now > 6 ? inYear - 12 : now - inYear > 5 ? inYear + 12 : inYear;
        }
    }

    private void SpreadToSubfolders(float[] folders)
    {
        for (var i = 0; i < _names.Folders.Length; i++)
        {
            var parent = _names.Folders[i].Parent;
            if (parent >= 0)
            {
                folders[i] = Math.Max(folders[i], (float)(folders[parent] * FolderFade));
            }
        }
    }

    private double Rarity(Evidence evidence, bool isCompound)
    {
        var found = 0;
        var whole = 0;
        for (var i = 0; i < _count; i++)
        {
            var match = Match(evidence, i);
            found += match >= 0.2 ? 1 : 0;
            whole += match >= 0.7 ? 1 : 0;
        }

        // Half of a compound may be common without the word being so.
        found = isCompound && whole > 0 ? whole : found;
        return found == 0 ? 0 : Math.Max(0.08, Math.Log((_count + 1.0) / found) / Math.Log(_count + 1.0));
    }

    /// <summary>How well an entry answers a group, from 0 to 1. More than one kind of evidence is better than one.</summary>
    private double Match(Evidence evidence, int entry)
    {
        double name = evidence.Name[entry];
        double text = evidence.Text[entry];
        var folder = evidence.Folder[_names.FolderOf[entry]] * InFolder;
        var best = Math.Max(name, Math.Max(text, folder));
        if (best <= 0)
        {
            return 0;
        }

        var rest = name + text + folder - best;
        var all = 1 - ((1 - best) * (1 - (0.25 * Math.Min(1, rest))));
        return Math.Min(1, Math.Max(all, evidence.Both?[entry] ?? 0) / Math.Max(evidence.TopWeight, 0.01));
    }

    // ---- Filters ----

    /// <summary>The folders that go by the name, with everything below them. Null when there are none.</summary>
    private bool[]? FindFolder(string hint)
    {
        var steps = hint.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries)
            .Select(step => string.Join(' ', TextNormalizer.Words(step)))
            .Where(step => step.Length > 1 || (step.Length == 1 && char.IsAsciiDigit(step[0])))
            .ToList();
        if (steps.Count == 0)
        {
            return null;
        }

        foreach (var fits in (Func<FolderNode, string, bool>[])[IsCalled, HasWords, HasStarts])
        {
            var found = new bool[_names.Folders.Length];
            var any = false;
            for (var i = 0; i < found.Length; i++)
            {
                var folder = _names.Folders[i];
                if (folder.Parent >= 0 && found[folder.Parent])
                {
                    found[i] = true;
                }
                else if (fits(folder, steps[^1]) && HasParents(i))
                {
                    found[i] = any = true;
                }
            }

            if (any)
            {
                return found;
            }

            bool HasParents(int at)
            {
                for (var step = steps.Count - 2; step >= 0; step--)
                {
                    do
                    {
                        at = _names.Folders[at].Parent;
                    }
                    while (at >= 0 && !fits(_names.Folders[at], steps[step]));

                    if (at < 0)
                    {
                        return false;
                    }
                }

                return true;
            }
        }

        return null;

        static bool IsCalled(FolderNode folder, string name) => folder.Plain == name || SamePlace(folder.Plain, name);

        static bool HasWords(FolderNode folder, string name) =>
            name.Split(' ').All(part => folder.Words.Any(word => word == part || (word.StartsWith(part, StringComparison.Ordinal) && DanishWords.IsInflection(part, word.AsSpan(part.Length)))));

        static bool HasStarts(FolderNode folder, string name) =>
            name.Split(' ').All(part => part.Length >= 3 && folder.Words.Any(word => word.StartsWith(part, StringComparison.Ordinal)));
    }

    /// <summary>Windows shows its own folders in Danish but may call them something else on the disk.</summary>
    private static bool SamePlace(string left, string right)
    {
        return Place(left) is { } place && place == Place(right);

        static string? Place(string name) => name switch
        {
            "downloads" or "overfoersler" => "downloads",
            "skrivebord" or "desktop" => "desktop",
            "dokumenter" or "documents" or "mine dokumenter" => "documents",
            "billeder" or "pictures" or "mine billeder" => "pictures",
            "musik" or "music" => "music",
            "videoer" or "videos" or "video" => "videos",
            _ => null,
        };
    }

    /// <summary>1 when the entry is within the filters, a little less when it only just is, and 0 when it is not.</summary>
    private double Fit(int i)
    {
        var entry = _names.Entries[i];
        if ((_query.Kinds.Count > 0 || _query.Extensions.Count > 0) && !IsAskedKind(entry))
        {
            return 0;
        }

        if (_allowedFolders is not null && !_allowedFolders[_names.FolderOf[i]])
        {
            return 0;
        }

        return FitsSize(entry) ? FitsPeriod(i) : 0;
    }

    /// <summary>An .iso is packed like a zip file, but it is a whole disk and nobody calls it one.</summary>
    private bool IsAskedKind(FileEntry entry) =>
        _query.Extensions.Contains(entry.Extension) || (_query.Kinds.Contains(entry.Kind) && !(entry.Kind == FileKind.Archive && entry.Extension == "iso"));

    /// <summary>A folder is only an answer to a question about size when folders were asked for.</summary>
    private bool FitsSize(FileEntry entry)
    {
        if (_query.MinSize is null && _query.MaxSize is null)
        {
            return true;
        }

        if (entry.IsFolder && !_query.Kinds.Contains(FileKind.Folder))
        {
            return false;
        }

        if (entry.IsFolder && _query.MaxSize == 0)
        {
            return IsEmptyFolder(entry); // and not one with an empty file in it
        }

        var size = SizeOf(entry);
        return size >= (_query.MinSize ?? 0) && size <= (_query.MaxSize ?? long.MaxValue);
    }

    private bool IsEmptyFolder(FileEntry entry) => _names.FolderAt(entry.Path) is var at && (at < 0 || _names.Folders[at].EntryCount == 0);

    private long SizeOf(FileEntry entry)
    {
        if (!entry.IsFolder)
        {
            return entry.Size;
        }

        _folderSizes ??= _names.FolderSizes();
        return _names.FolderAt(entry.Path) is >= 0 and var at ? _folderSizes[at] : 0;
    }

    private enum SaysPeriod : byte
    {
        No,
        OtherYear,
        Yes,
    }

    /// <summary>For each file and folder whether its name, or a folder it lies in, says "sommer" when that was asked for.</summary>
    private SaysPeriod[] FindPeriodNames()
    {
        var entries = new bool[_count];
        foreach (var name in _query.PeriodNames)
        {
            _names.FindContaining(name, (word, at) =>
            {
                var text = _names.Word(word);
                if (at > 0 || text is "july" || text.StartsWith("juli"))
                {
                    return;
                }

                foreach (var entry in _names.EntriesWith(word))
                {
                    entries[entry] = true;
                }
            });
        }

        // The middle is away from the ends, so the time zone does not matter. A winter or Christmas has two years.
        var first = (_query.FromUtc ?? DateTime.MinValue).AddDays(_query.FromUtc is null ? 0 : 1).Year;
        var last = (_query.ToUtc ?? DateTime.MaxValue).AddDays(_query.ToUtc is null ? 0 : -1).Year;
        var says = new SaysPeriod[_count];
        var folders = new SaysPeriod[_names.Folders.Length];
        for (var i = 0; i < _count; i++)
        {
            if (entries[i])
            {
                var year = _names.Documents[i].Date.Year;
                says[i] = year == 0 || (year >= first && year <= last) ? SaysPeriod.Yes : SaysPeriod.OtherYear;
                if (_names.Entries[i].IsFolder && _names.FolderAt(_names.Entries[i].Path) is >= 0 and var at)
                {
                    folders[at] = says[i];
                }
            }
        }

        for (var i = 0; i < folders.Length; i++)
        {
            folders[i] = folders[i] == SaysPeriod.No && _names.Folders[i].Parent is >= 0 and var parent ? folders[parent] : folders[i];
        }

        for (var i = 0; i < _count; i++)
        {
            says[i] = says[i] == SaysPeriod.No ? folders[_names.FolderOf[i]] : says[i];
        }

        return says;
    }

    private double FitsPeriod(int i)
    {
        if (_query.FromUtc is null && _query.ToUtc is null)
        {
            return 1;
        }

        var entry = _names.Entries[i];
        var isWithin = Within(entry.ModifiedUtc, entry.ModifiedUtc) || Within(entry.CreatedUtc, entry.CreatedUtc);
        switch (_periodInNames?[i])
        {
            case SaysPeriod.Yes:
                // "Sommerferie" without a year may be from any summer, so the dates still count.
                return isWithin ? NamedPeriod : _names.Documents[i].Date.Year > 0 || Within(entry.ModifiedUtc.AddDays(-150), entry.ModifiedUtc) ? 1 : LaterYear;
            case SaysPeriod.OtherYear:
                return isWithin ? LaterYear : 0;
        }

        var said = _names.Documents[i].Date;
        var (year, month) = AskedPeriod();
        if (year > 0 && said.Year == year && (month == 0 || said.Month == month))
        {
            return 1; // "Lønseddel 2025-12" is from December, whenever it was saved
        }

        if (month > 0 && said.Month == month && said.Year == 0 && Within(entry.ModifiedUtc.AddDays(-45), entry.ModifiedUtc.AddDays(45)))
        {
            return 1;
        }

        var saysOther = year > 0 && said.Year > 0 && (said.Year != year || (month > 0 && said.Month > 0 && said.Month != month));
        return Within(entry.ModifiedUtc, entry.ModifiedUtc) ? (saysOther ? 0.75 : 1)
            : Within(entry.CreatedUtc, entry.CreatedUtc) ? 0.8
            : 0;
    }

    private bool Within(DateTime first, DateTime last) =>
        (_query.FromUtc is not { } from || last >= from) && (_query.ToUtc is not { } to || first < to);

    /// <summary>The year, and the month if it is only one, that the filter covers exactly.</summary>
    private (int Year, int Month) AskedPeriod()
    {
        if (_query.FromUtc is not { } from || _query.ToUtc is not { } to)
        {
            return default;
        }

        var middle = from + ((to - from) / 2); // away from the ends, so the time zone does not matter
        return (to - from).TotalDays switch
        {
            > 364 and < 367 when from.AddDays(2).Year == middle.Year => (middle.Year, 0),
            > 27 and < 32 when from.AddDays(2).Month == middle.Month && to.AddDays(-2).Month == middle.Month && from.AddDays(1).Day <= 2 => (middle.Year, middle.Month),
            _ => default,
        };
    }

    // ---- Order ----

    private (List<Ranked> Best, int Total) RankByFilters(int limit)
    {
        var ranked = new List<Ranked>();
        var filesOnly = !_query.Kinds.Contains(FileKind.Folder) &&
            (_query.Sort != SortOrder.Relevance || _query.FromUtc is not null || _query.ToUtc is not null || _query.MinSize is not null || _query.MaxSize is not null);
        for (var i = 0; i < _count; i++)
        {
            Breathe(i);
            var entry = _names.Entries[i];
            if (filesOnly && entry.IsFolder)
            {
                continue;
            }

            var fit = Fit(i);
            if (fit <= 0)
            {
                continue;
            }

            var traits = _names.Folders[_names.FolderOf[i]].Traits;
            var order = traits.HasFlag(EntryTraits.Generated) ? 0.1
                : _query.Sort == SortOrder.Largest || _wantsCode ? 1
                : traits.HasFlag(EntryTraits.InProject) ? 0.4
                : entry.IsFolder && _query.Kinds.Count == 0 ? 0.3
                : 1;
            ranked.Add(new Ranked(i, order, SortKey(entry), false));
        }

        return (Top(ranked, limit, Compare), ranked.Count);
    }

    private (List<Ranked> Best, int Total) RankByWords(int limit, bool relaxed)
    {
        var total = _evidence.Sum(evidence => evidence.Weight);
        if (total <= 0)
        {
            return ([], 0);
        }

        var evidences = _evidence.Where(evidence => evidence.Weight > 0).ToArray();
        var demands = evidences.Count(evidence => evidence.IsDemand);
        _key = FindKey();
        var scores = new double[_count];
        var excused = _query.Sort == SortOrder.Relevance ? null : new bool[_count];
        for (var i = 0; i < _count; i++)
        {
            Breathe(i);
            var sum = 0.0;
            var missing = 0.0;
            var missed = 0;
            var inName = 0.0;
            var named = 0;
            foreach (var evidence in evidences)
            {
                var match = Match(evidence, i);
                if (match <= 0 && evidence.IsDemand && IsExcused(evidence, i))
                {
                    sum += Excused * evidence.Weight;
                    if (excused is not null)
                    {
                        excused[i] = true; // "min første lønseddel fra novafikt" is not an older one from somewhere else
                    }

                    continue;
                }

                if (match <= 0)
                {
                    missing += evidence.IsDemand ? evidence.Weight : 0;
                    missed += evidence.IsDemand ? 1 : 0;
                    continue;
                }

                sum += match * evidence.Weight;
                var nameHas = Math.Min(1, evidence.Name[i] / evidence.TopWeight);
                if (nameHas > Synonyms.Related)
                {
                    inName += nameHas;
                    named += evidence.IsDemand ? 1 : 0;
                }
            }

            if (sum <= 0 || (demands > 0 && missed == demands))
            {
                continue;
            }

            var fit = relaxed ? 0.5 : Fit(i);
            if (fit <= 0)
            {
                continue;
            }

            var score = sum / total * (missed == 0 ? 1 : Math.Pow(1 - (missing / total), MissingPower)) * fit * Prior(i, inName, hasAll: demands > 1 && named == demands) *
                (demands > 1 ? 1 + (AllInName * named * named / (demands * demands)) + (named == demands && IsInOrder(evidences, i) ? InOrder : 0) : 1);

            // Files with everything first: their half of the scale is above the others'.
            scores[i] = Math.Clamp((score / Scale) + (missed == 0 ? 0.5 : 0), NoMatch, 1);
        }

        PutCopiesBelow(scores);
        var ranked = new List<Ranked>();
        var best = scores.Length == 0 ? 0 : scores.Max();
        var good = best > 0.5 ? 0.5 + ((best - 0.5) * GoodMatch) : best * GoodMatch;
        var rest = new List<Ranked>();
        bool IsGood(int i) => scores[i] >= good && !excused![i];
        var needsWritten = excused is not null && Enumerable.Range(0, _count).Any(i => IsGood(i) && IsAsWritten(evidences, i));
        for (var i = 0; i < _count; i++)
        {
            if (scores[i] > 0)
            {
                (excused is null || (IsGood(i) && (!needsWritten || IsAsWritten(evidences, i))) ? ranked : rest).Add(new Ranked(i, scores[i], SortKey(_names.Entries[i]), relaxed));
            }
        }

        // "Nyeste cv" is the newest among the files that really are a cv, and only then the others.
        var top = Top(ranked, limit, _query.Sort == SortOrder.Relevance ? Compare : CompareKey);
        top.AddRange(Top(rest, limit - top.Count, Compare));
        return (top, ranked.Count + rest.Count);
    }

    private bool IsInOrder(Evidence[] evidences, int entry)
    {
        var words = _names.Documents[entry].Words;
        var last = -1;
        foreach (var evidence in evidences)
        {
            if (evidence.IsDemand)
            {
                var at = Array.FindIndex(words, evidence.Words.Contains);
                if (at <= last)
                {
                    return false;
                }

                last = at;
            }
        }

        return true;
    }

    /// <summary>
    /// "Nyeste formelsamling" is the newest that is called so, and not a newer "cheat sheet", and "nyeste lønseddel december"
    /// is from a December. A folder is new whenever anything in it is.
    /// </summary>
    private bool IsAsWritten(Evidence[] evidences, int entry) =>
        (!_names.Entries[entry].IsFolder || _query.Kinds.Contains(FileKind.Folder)) &&
        Array.TrueForAll(evidences, evidence =>
            evidence.IsDemand ? evidence.Written![entry] >= (float)(WordMatch.Inside * evidence.TopWeight)
            : (evidence.Year == 0 && evidence.Month == 0) || evidence.Name[entry] >= (float)(NameDateFits * evidence.TopWeight));

    /// <summary>
    /// The longest word asked for, when a few names have all of it: "samarbejdskontrakt" is as good as the name of the
    /// file. Null when there is no such word.
    /// </summary>
    private Evidence? FindKey()
    {
        var longest = _evidence.Where(evidence => evidence.IsDemand && !evidence.IsOrigin).MaxBy(evidence => evidence.Group.Alternatives[0].Text.Length);
        if (longest is null || longest.Group.Alternatives[0].Text.Length < KeyLength)
        {
            return null;
        }

        var most = FewNames + (_count / 1000);
        var whole = 0;
        for (var i = 0; i < _count && whole <= most; i++)
        {
            whole += HasWholeWord(longest, i) ? 1 : 0;
        }

        return whole > 0 && whole <= most ? longest : null;
    }

    private static bool HasWholeWord(Evidence evidence, int entry) => evidence.Name[entry] >= WordMatch.Inflected * 0.95 * evidence.TopWeight;

    /// <summary>
    /// Whether a file with the key word in its name may do without another word: a short one such as "p3", or where the
    /// file is from. Then the word counts by half, so a file that has it is still better.
    /// </summary>
    private bool IsExcused(Evidence missing, int entry) =>
        _key is not null && missing != _key && HasWholeWord(_key, entry) && (missing.IsOrigin || missing.Group.Alternatives[0].Text.Length <= 3);

    /// <summary>The first <paramref name="limit"/> in order, without sorting the thousands behind them.</summary>
    private static List<Ranked> Top(List<Ranked> items, int limit, Comparison<Ranked> compare)
    {
        if (limit <= 0)
        {
            return [];
        }

        if (items.Count > limit * 2)
        {
            var worstFirst = new PriorityQueue<Ranked, Ranked>(limit + 1, Comparer<Ranked>.Create((left, right) => compare(right, left)));
            foreach (var item in items)
            {
                if (worstFirst.Count < limit)
                {
                    worstFirst.Enqueue(item, item);
                }
                else if (compare(item, worstFirst.Peek()) < 0)
                {
                    worstFirst.DequeueEnqueue(item, item);
                }
            }

            items = [.. worstFirst.UnorderedItems.Select(item => item.Element)];
        }

        items.Sort(compare);
        return items.Count > limit ? items[..limit] : items;
    }

    /// <summary>What speaks for or against a file whatever was asked: its kind, its place, its age and how much of its name was asked for.</summary>
    private double Prior(int i, double inName, bool hasAll)
    {
        var entry = _names.Entries[i];
        var traits = _names.Folders[_names.FolderOf[i]].Traits;
        var asked = IsAskedKind(entry);
        var value = asked ? 1 : entry.Kind switch
        {
            FileKind.Pdf or FileKind.Document => 1,
            FileKind.Spreadsheet or FileKind.Presentation => 0.98,
            FileKind.Folder => _query.AsksWhereAll ? 1.12 : _asksForProject ? 1.03 : 0.95,
            FileKind.Text or FileKind.Image => 0.93,
            FileKind.Video or FileKind.Audio => 0.9,
            FileKind.Archive => 0.85,
            FileKind.Installer => 0.8,
            FileKind.Code => _wantsCode ? 1 : 0.6,
            _ => 0.75,
        };

        if (traits.HasFlag(EntryTraits.Generated))
        {
            value *= 0.25;
        }
        else if (traits.HasFlag(EntryTraits.InProject) && !_wantsCode)
        {
            value *= traits.HasFlag(EntryTraits.Asset) || entry.Kind is FileKind.Image ? 0.6 : 0.85;
        }

        var age = Math.Max(0, (_now - entry.ModifiedUtc).TotalDays);
        var fresh = Math.Exp(-age / 365);
        var covered = Math.Min(1, inName / _names.Documents[i].PartCount);
        return value * (1 + ((hasAll ? New / 2 : New) * (_asksForOld ? 1 - fresh : fresh))) * (1 + ((hasAll ? NothingElseWithAll : NothingElse) * covered));
    }

    /// <summary>"x (1).pdf" goes right after "x.pdf" when both fit the question about equally well.</summary>
    private void PutCopiesBelow(double[] scores)
    {
        foreach (var copy in _names.Copies)
        {
            var original = scores[_names.Originals[copy]];
            if (original > 0 && original >= scores[copy] * 0.85)
            {
                scores[copy] = Math.Min(scores[copy], original * 0.9999);
            }
        }
    }

    private long SortKey(FileEntry entry)
    {
        // A file that only came within the period, and was changed long before, counts from the day it came.
        var date = _query.FromUtc is null || Within(entry.ModifiedUtc, entry.ModifiedUtc) ? entry.ModifiedUtc : entry.CreatedUtc;
        return _query.Sort switch
        {
            SortOrder.Oldest => -date.Ticks,
            SortOrder.Largest => SizeOf(entry),
            SortOrder.Smallest => -SizeOf(entry),
            _ => date.Ticks,
        };
    }

    private int Compare(Ranked left, Ranked right)
    {
        var order = right.Score.CompareTo(left.Score);
        return order != 0 ? order : CompareKey(left, right);
    }

    private int CompareKey(Ranked left, Ranked right)
    {
        var order = right.SortKey.CompareTo(left.SortKey);
        return order != 0 ? order : string.CompareOrdinal(_names.Entries[left.Entry].Path, _names.Entries[right.Entry].Path);
    }

    private void Breathe(int i)
    {
        if ((i & 0xFFF) == 0)
        {
            _cancellationToken.ThrowIfCancellationRequested();
        }
    }

    // ---- Showing a hit ----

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
            parts.Add(mistake ? "Navnet ligner" : partly ? "Navnet passer delvist" : "Navnet passer");
        }

        if (text)
        {
            parts.Add(_names.Entries[hit.Entry].IsFolder ? (parts.Count == 0 ? "Filerne i mappen passer" : "filerne i mappen passer")
                : parts.Count == 0 ? "Står inde i filen" : "resten står inde i filen");
        }

        if (folder is not null && parts.Count < 2)
        {
            parts.Add((parts.Count == 0 ? "Ligger i mappen " : "ligger i mappen ") + folder);
        }

        var reason = parts.Count == 0 ? "Datoen passer" : string.Join(", ", parts);
        return hit.Relaxed ? reason + ", men ikke det andet, du bad om"
            : missed.Count > 0 ? $"{reason}, men ikke {string.Join(" og ", missed)}"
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
            return entry.IsFolder && IsEmptyFolder(entry) ? "Mappen er tom" : "Fylder " + Size(SizeOf(entry));
        }

        if (_query.FromUtc is not null || _query.ToUtc is not null || _query.Sort != SortOrder.Relevance)
        {
            return "Datoen passer";
        }

        return _allowedFolders is not null ? "Ligger i mappen " + _query.FolderHint : FileKinds.DanishName(entry.Kind);
    }

    private static string Size(long bytes)
    {
        var danish = System.Globalization.CultureInfo.GetCultureInfo("da-DK");
        return bytes switch
        {
            >= 1L << 30 => string.Create(danish, $"{bytes / (double)(1L << 30):0.#} GB"),
            >= 1L << 20 => string.Create(danish, $"{bytes / (double)(1L << 20):0.#} MB"),
            >= 1L << 10 => string.Create(danish, $"{bytes / (double)(1L << 10):0} KB"),
            _ => $"{bytes} byte",
        };
    }
}
