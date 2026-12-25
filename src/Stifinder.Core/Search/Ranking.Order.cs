using Stifinder.Core.Model;

namespace Stifinder.Core.Search;

/// <content>Weighs the evidence and puts the files in order.</content>
internal sealed partial class Ranking
{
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
}
