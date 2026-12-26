using Stifinder.Core.Model;
using Stifinder.Core.Text;

namespace Stifinder.Core.Search;

internal readonly record struct Ranked(int Entry, double Score, long SortKey, bool Relaxed);

/// <summary>One search: finds the evidence for each word, weighs it, and puts the files in order.</summary>
internal sealed partial class Ranking : IDisposable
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

        // "Filer jeg har ændret i dag" is all of them from today, unless one is called something with "ændret". And in "the
        // letter I got yesterday" there is nothing to go by but the day.
        if ((_query.HasFilters || _query.Sort != SortOrder.Relevance) &&
            groups.TrueForAll(group => group.Alternatives.Max(term => term.Weight) < SoftWords.Demand) &&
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
}
