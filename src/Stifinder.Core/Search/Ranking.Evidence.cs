using System.Buffers;
using Stifinder.Core.Model;
using Stifinder.Core.Text;

namespace Stifinder.Core.Search;

/// <content>How each word of the question is found: in names, folders and texts.</content>
internal sealed partial class Ranking
{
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
        if (bestAsWritten < WordMatch.Inside && !evidence.IsPhrase)
        {
            FindMistakes(evidence, group, foundInText);
        }

        if (halves is not null)
        {
            FindHalves(evidence, halves, group.Alternatives[0].Weight);
        }
        else if (!evidence.IsPhrase && IsOnlyRelated(evidence) && QueryParser.WordsOf(typed) is { } apart)
        {
            // No "knitting pattern" anywhere, but maybe a pattern for something knitted.
            halves = apart;
            FindHalves(evidence, apart, group.Alternatives[0].Weight, areWords: true);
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

    /// <summary>True when neither the word nor another word for the same is anywhere.</summary>
    private bool IsOnlyRelated(Evidence evidence)
    {
        var most = (float)(Synonyms.Related * evidence.TopWeight * 1.001);
        return Most(evidence.Name, _count) <= most && Most(evidence.Folder, _names.Folders.Length) <= most && Most(evidence.Text, _count) <= most * (InText + InTextRange);

        static float Most(float[] values, int length)
        {
            var max = 0f;
            for (var i = 0; i < length; i++)
            {
                max = Math.Max(max, values[i]);
            }

            return max;
        }
    }

    /// <summary>
    /// Looks for each half of a compound by itself. The halves may be in different places: "studiepapirer" are the papers
    /// in the folder Studie, and a "skoleaftale" may be called "Aftale" and have the school in the text.
    /// </summary>
    /// <param name="areWords">True when each half was a word of its own in the question, and may be as short as "job".</param>
    private void FindHalves(Evidence evidence, QueryParser.CompoundHalves halves, double weight, bool areWords = false)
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

            FindInText(half, half.Terms, shortest: areWords ? 3 : 4);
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

    /// <param name="shortest">A word that only helps must have as many letters to be looked for in the texts.</param>
    /// <returns>True when the word as it was written, or one that means the same, is in a text.</returns>
    private bool FindInText(Evidence evidence, IReadOnlyList<SearchTerm> alternatives, int shortest = 4)
    {
        // At most three questions to the index instead of one for each word: the word as it was written, other words for
        // the same, and the looser ways to say it. The first is kept apart, as "rent" for "husleje" also finds "renten".
        var words = alternatives.Where(term => !term.Text.StartsWith('.') && (term.Text.Length > 1 || term.Weight >= 1)).ToList();
        if (words.Count == 0 || (evidence.TopWeight < SoftWords.Demand && words[0].Text.Length < shortest))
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
    /// <param name="isInText">
    /// Something in a text fits. When that is only a longer word that begins the same, it says nothing about the spelling,
    /// and a name that is almost what was written is the better guess.
    /// </param>
    private void FindMistakes(Evidence evidence, TermGroup group, bool isInText)
    {
        var written = group.Alternatives.TakeWhile(term => term.Weight >= 0.9).Select(term => term.Text).ToList();
        if (written.Count == 0 || written.Any(DanishWords.IsKnown) || (DanishWords.SplitCompound(written[0]) is { } parts && DanishWords.IsKnown(parts.Modifier)))
        {
            return; // spelled right, there just is no such file
        }

        var misspelled = written.Find(CloseWords.CanBeMisspelled);
        if (misspelled is null || (isInText && written.Exists(_index.HasWord)))
        {
            return;
        }

        var close = new CloseWords(misspelled, CloseWords.Allowed(misspelled));
        for (var word = 0; word < _names.WordCount; word++)
        {
            close.Try(_names.Word(word));
        }

        foreach (var word in isInText ? [] : DanishWords.AllKnown)
        {
            close.Try(word);
        }

        if (!Correct(close) && !isInText && _lookups++ < MostLookups)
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
}
