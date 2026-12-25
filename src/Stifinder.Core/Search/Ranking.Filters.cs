using Stifinder.Core.Model;
using Stifinder.Core.Text;

namespace Stifinder.Core.Search;

/// <content>Which files may be shown at all: folder, kind, size and time.</content>
internal sealed partial class Ranking
{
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
}
