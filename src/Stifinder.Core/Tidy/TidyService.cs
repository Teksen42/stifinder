using System.Collections.Concurrent;
using Stifinder.Core.Model;
using Stifinder.Core.Settings;
using Stifinder.Core.Windows;
using static Stifinder.Core.Text.Speech;

namespace Stifinder.Core.Tidy;

/// <summary>
/// Suggests how a messy folder can be sorted, carries out what the user ticks, and undoes it again. Only loose files
/// directly in the folder are touched. Every move is in the journal before it is made.
/// </summary>
public sealed partial class TidyService : ITidyService, IDisposable
{
    private static readonly TimeSpan OldInstaller = TimeSpan.FromDays(30);

    /// <summary>
    /// Explorer, Office and most other programs still stop at 260 characters with the end mark. This program does not,
    /// but a file the user can open today must not be moved to where only this program can reach it.
    /// </summary>
    private const int LongestForOtherPrograms = 259;

    private readonly AppPaths _paths;
    private readonly IFileOperations _files;
    private readonly IAssistant _assistant;
    private readonly Func<AppSettings> _settings;
    private readonly TimeProvider _time;
    private readonly TidyGuard _guard;

    /// <summary>One tidy-up or undo at a time.</summary>
    private readonly SemaphoreSlim _turn = new(1, 1);

    /// <summary>What the files looked like when they were suggested, by path. Lets the program see that one has changed since.</summary>
    private readonly ConcurrentDictionary<string, Suggested> _suggested = new(StringComparer.OrdinalIgnoreCase);

    public TidyService(AppPaths paths, IFileOperations files, IAssistant assistant, Func<AppSettings> settings, TimeProvider? time = null)
        : this(paths, files, assistant, settings, time, ProtectedPlaces.OnThisComputer(paths))
    {
    }

    /// <summary>For tests, which run in the temp folder. The real program refuses that one.</summary>
    internal TidyService(
        AppPaths paths, IFileOperations files, IAssistant assistant, Func<AppSettings> settings, TimeProvider? time, ProtectedPlaces places)
    {
        _paths = paths;
        _files = files;
        _assistant = assistant;
        _settings = settings;
        _time = time ?? TimeProvider.System;
        _guard = new TidyGuard(places);
    }

    /// <summary>How the journal is opened. The tests look at what reaches the disk.</summary>
    internal Func<string, FileMode, FileAccess, FileStream> OpenJournal { get; init; } = JournalFile.Open;

    private sealed record Suggested(long Size, DateTime ModifiedUtc, LooseFile? Original);

    private DateTime NowUtc => _time.GetUtcNow().UtcDateTime;

    public Task<TidyPlan> PlanAsync(string folder, bool useAi, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(folder);
        return Task.Run(() => MakePlanAsync(folder, useAi, cancellationToken), cancellationToken);
    }

    /// <summary>
    /// Progress is the number of files handled so far. Cancelling is not an error: it stops before the next file, and
    /// the outcome tells what was done, which can be undone. When the folder is refused every item comes back as a
    /// failure, and the journal id is empty.
    /// </summary>
    public Task<TidyOutcome> ExecuteAsync(string root, IReadOnlyList<TidyItem> items, IProgress<int>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(items);
        return InTurnAsync(() => Execute(root, items, progress, cancellationToken));
    }

    public IReadOnlyList<TidyHistoryItem> History() =>
    [
        .. JournalFile.ReadAll(_paths.JournalFolder)
            .Select(journal =>
            {
                // The disk is asked once for each file. What was put back is known without asking.
                var happened = journal.Entries
                    .Select(entry => (Entry: entry, Fate: entry.Closed ? Fate.Moved : entry.Fate))
                    .Where(item => item.Fate != Fate.NotMoved)
                    .ToList();
                var recycled = happened.Count(item => item.Entry.IsRecycle);
                var uncertain = journal.Undone ? 0 : happened.Count(item => item.Fate == Fate.Unknown);
                return new TidyHistoryItem(journal.Id, journal.Root, journal.TimeUtc, happened.Count - recycled, recycled, journal.Undone) { Uncertain = uncertain };
            })
            .Where(item => item.Moved + item.Recycled > 0),
    ];

    /// <summary>
    /// <see cref="UndoOutcome.Failures"/> also holds what the user should know about files that did come back: that one
    /// got a new name, or that one is in the Recycle Bin. When a file is missing the tidy-up does not count as undone,
    /// and it can be undone again when the file is back.
    /// </summary>
    public Task<UndoOutcome> UndoAsync(string journalId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(journalId);
        return InTurnAsync(() => Undo(journalId, cancellationToken));
    }

    public void Dispose() => _turn.Dispose();

    private async Task<T> InTurnAsync<T>(Func<T> work)
    {
        await _turn.WaitAsync().ConfigureAwait(false);
        try
        {
            return await Task.Run(work).ConfigureAwait(false);
        }
        finally
        {
            _turn.Release();
        }
    }

    private async Task<TidyPlan> MakePlanAsync(string folder, bool useAi, CancellationToken cancellationToken)
    {
        if (Locate(folder, out var root) is { } refusal)
        {
            return new TidyPlan(root, [], false, null, refusal, null);
        }

        FolderContent content;
        try
        {
            content = LooseFiles.Read(root, NowUtc, cancellationToken);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new TidyPlan(root, [], false, null, Say("Windows giver ikke lov til at se, hvad der er i mappen.", "Windows does not allow a look at what is in the folder."), null);
        }

        if (content.IsEmpty)
        {
            return new TidyPlan(root, [], false, Say("Mappen er tom.", "The folder is empty."), null, null);
        }

        var bin = await ForTheBinAsync(content.Files, cancellationToken).ConfigureAwait(false);
        var recycled = bin.Select(suggestion => suggestion.File).ToHashSet();
        var files = content.Files.Where(file => file.CanMove && !recycled.Contains(file)).ToList();

        // A project file among the loose files means that the code next to it may only work where it is.
        if (TidyGuard.IsProject(root))
        {
            files.RemoveAll(file => file.Kind == FileKind.Code);
        }

        files.RemoveAll(file => IsWebPageWithFiles(file, content));

        var rootName = Path.GetFileName(root);
        AiSorting? ai = null;
        string? notice = null;
        if (useAi && files.Count > 0)
        {
            if (_settings().AiEnabled && _assistant.IsReady)
            {
                ai = await AiSorter.SortAsync(_assistant, rootName, files, content.Targets, cancellationToken).ConfigureAwait(false);
                notice = ai.Notice;
            }
            else
            {
                notice = Say(
                    "Claude er ikke slået til eller mangler en nøgle. Forslaget er lavet ud fra navne og filtyper.",
                    "Claude is not switched on or has no key. The suggestion is made from names and file types.");
            }
        }

        var placements = ai is null
            ? TidyRules.Sort(files, content.Targets, rootName, files.Count)
            : [.. ai.Placements, .. TidyRules.Sort(ai.Left, [.. content.Targets, .. ai.Folders], rootName, files.Count)];
        placements = OnlySensible(placements, content, rootName, files.Count, ai is null ? int.MaxValue : AiSorter.MaxNewFolders);

        var items = placements
            .OrderBy(placement => placement.Folder, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(placement => placement.File.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(placement => new TidyItem(
                placement.File.Path,
                TidyAction.Move,
                placement.Folder,
                placement.File.CloudOnly ? placement.Reason + Say(
                    ". Ligger kun i OneDrive og flyttes uden at blive hentet",
                    ". Only in OneDrive, and moved without being downloaded") : placement.Reason,
                SelectedByDefault: true))
            .Concat(bin.Select(suggestion => new TidyItem(suggestion.File.Path, TidyAction.Recycle, null, suggestion.Reason, SelectedByDefault: false)))
            .ToList();
        Remember(root, placements, bin);
        return new TidyPlan(root, items, ai is { Answered: true }, Summarize(placements, bin.Count, content.Files.Count, content.Files.Count(file => file.IsNew), ai?.Summary), null, notice);
    }

    private sealed record BinSuggestion(LooseFile File, string Reason, LooseFile? Original);

    /// <summary>
    /// Old installers and exact copies. A file that is only in OneDrive is never here: Windows deletes those without
    /// using the Recycle Bin.
    /// </summary>
    private async Task<List<BinSuggestion>> ForTheBinAsync(IReadOnlyList<LooseFile> files, CancellationToken cancellationToken)
    {
        var bin = files
            .Where(file => file.CanMove && !file.CloudOnly && TidyRules.IsInstaller(file) && NowUtc - file.ModifiedUtc > OldInstaller)
            .Select(file => new BinSuggestion(file, Say($"Installationsfil fra {TidyMessages.Date(file.Modified)}", $"Installer from {TidyMessages.Date(file.Modified)}"), null))
            .ToList();
        var installers = bin.Select(suggestion => suggestion.File).ToHashSet();
        var copies = await Duplicates.FindAsync(files.Where(file => !installers.Contains(file)), cancellationToken).ConfigureAwait(false);
        bin.AddRange(copies
            .Where(pair => pair.Copy.CanMove)
            .Select(pair => new BinSuggestion(pair.Copy, Say($"Præcis kopi af {pair.Original.Name}", $"Exact copy of {pair.Original.Name}"), pair.Original)));
        return bin;
    }

    /// <summary>A browser saves "side.html" with a folder "side_files". They only work next to each other.</summary>
    private static bool IsWebPageWithFiles(LooseFile file, FolderContent content) =>
        file.Kind == FileKind.Code &&
        content.Targets.Concat(content.Taken).Any(name =>
            name.Equals(Path.GetFileNameWithoutExtension(file.Name) + "_files", StringComparison.OrdinalIgnoreCase) ||
            name.Equals(Path.GetFileNameWithoutExtension(file.Name) + "-filer", StringComparison.OrdinalIgnoreCase));

    /// <summary>Takes out what would not make the folder tidier, whoever suggested it.</summary>
    private static List<Placement> OnlySensible(IReadOnlyList<Placement> placements, FolderContent content, string rootName, int files, int maxNewFolders)
    {
        var existing = content.Targets.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var groups = placements
            .GroupBy(placement => placement.Folder, StringComparer.OrdinalIgnoreCase)
            .Where(group => existing.Contains(group.Key) ||
                (group.Count() > 1 && !content.Taken.Contains(group.Key) && !FolderNames.MeansTheSame(group.Key, rootName)))
            .ToList();
        var tooMany = groups.Where(group => !existing.Contains(group.Key)).OrderByDescending(group => group.Count()).Skip(maxNewFolders).ToHashSet();
        groups.RemoveAll(tooMany.Contains);

        // Everything into one new folder is the same mess one level down.
        return groups is [var only] && !existing.Contains(only.Key) && only.Count() * 5 >= files * 4
            ? []
            : [.. groups.SelectMany(group => group)];
    }

    private static string Summarize(IReadOnlyList<Placement> placements, int bin, int loose, int recent, string? fromClaude)
    {
        if (placements.Count == 0 && bin == 0)
        {
            var wait = Say(
                "fra det seneste døgn. Nye filer bliver liggende, til de er et døgn gamle.",
                "from the last 24 hours. New files stay where they are until they are a day old.");
            return loose == 0 ? Say("Her ser ryddeligt ud. Der ligger ingen løse filer i mappen.", "It looks tidy here. There are no loose files in the folder.")
                : recent == 0 ? Say("Her ser allerede ryddeligt ud. Der er ikke noget, der er værd at flytte.", "It already looks tidy here. There is nothing worth moving.")
                : recent == loose && loose > 1 ? Say($"Alle {TidyMessages.Files(loose)} er {wait}", $"All {TidyMessages.Files(loose)} are {wait}")
                : Say(
                    $"Der er ikke noget, der er værd at flytte lige nu. {TidyMessages.Files(recent)} er {wait}",
                    $"There is nothing worth moving right now. {TidyMessages.Files(recent)} {(recent == 1 ? "is" : "are")} {wait}");
        }

        var parts = new List<string>();
        if (placements.Count > 0)
        {
            var (files, folders) = (TidyMessages.Files(placements.Count), TidyMessages.Folders(placements.Select(placement => placement.Folder).Distinct(StringComparer.OrdinalIgnoreCase).Count()));
            parts.Add(Say($"{files} kan sorteres i {folders}.", $"{files} can be sorted into {folders}."));
        }

        if (fromClaude is not null)
        {
            parts.Add(fromClaude);
        }

        if (bin > 0)
        {
            parts.Add(Say(
                $"{TidyMessages.Files(bin)} kan lægges i papirkurven, hvis du selv sætter flueben ved {(bin == 1 ? "den" : "dem")}.",
                $"{TidyMessages.Files(bin)} can go in the Recycle Bin if you tick {(bin == 1 ? "it" : "them")} yourself."));
        }

        var staying = loose - placements.Count - bin;
        if (staying > 0)
        {
            var why = recent == 0 ? "."
                : recent < staying ? Say($". {TidyMessages.Files(recent)} er fra det seneste døgn.", $". {TidyMessages.Files(recent)} {(recent == 1 ? "is" : "are")} from the last 24 hours.")
                : Say($", fordi {(staying == 1 ? "den" : "de")} er fra det seneste døgn.", $", because {(staying == 1 ? "it is" : "they are")} from the last 24 hours.");
            parts.Add(Say(
                $"{TidyMessages.Files(staying)} bliver liggende{why}",
                $"{TidyMessages.Files(staying)} {(staying == 1 ? "stays" : "stay")} where {(staying == 1 ? "it is" : "they are")}{why}"));
        }

        return string.Join(' ', parts);
    }

    private void Remember(string root, IReadOnlyList<Placement> placements, List<BinSuggestion> bin)
    {
        foreach (var path in _suggested.Keys.Where(path => TidyGuard.IsSame(Path.GetDirectoryName(path) ?? "", root)))
        {
            _suggested.TryRemove(path, out _);
        }

        foreach (var file in placements.Select(placement => placement.File))
        {
            _suggested[file.Path] = new Suggested(file.Size, file.ModifiedUtc, null);
        }

        foreach (var (file, _, original) in bin)
        {
            _suggested[file.Path] = new Suggested(file.Size, file.ModifiedUtc, original);
        }
    }

    /// <summary>Finds the folder and says why it cannot be tidied, or null when it can.</summary>
    private string? Locate(string folder, out string root)
    {
        root = folder;
        try
        {
            if (string.IsNullOrWhiteSpace(folder))
            {
                return Say("Der er ikke valgt en mappe.", "No folder has been chosen.");
            }

            root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
            return FolderNames.HasBrokenCharacter(root)
                ? Say(
                    "Der er et tegn i mappens navn, som er gået i stykker. Så ville oprydningen ikke kunne fortrydes. Giv mappen et andet navn først.",
                    "There is a broken character in the name of the folder. The tidy-up could not have been undone. Give the folder another name first.")
                : _guard.Refuse(root) ?? (Directory.Exists(root) ? null : Say("Mappen findes ikke.", "The folder does not exist."));
        }
        catch (Exception e) when (e is ArgumentException or IOException or NotSupportedException or UnauthorizedAccessException)
        {
            return Say("Stien til mappen kan ikke bruges.", "The path to the folder cannot be used.");
        }
    }

    private TidyOutcome Execute(string folder, IReadOnlyList<TidyItem> items, IProgress<int>? progress, CancellationToken cancellationToken)
    {
        if (Locate(folder, out var root) is { } refusal)
        {
            return new TidyOutcome("", 0, 0, [.. items.Select(item => new TidyFailure(item.SourcePath, refusal))]);
        }

        JournalFile journal;
        try
        {
            journal = JournalFile.Create(_paths.JournalFolder, root, NowUtc, OpenJournal);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            var noJournal = Say(
                "Listen, som oprydningen kan fortrydes med, kunne ikke gemmes, så intet er flyttet.",
                "The list that lets you undo the tidy-up could not be saved, so nothing has been moved.");
            return new TidyOutcome("", 0, 0, [.. items.Select(item => new TidyFailure(item.SourcePath, noJournal))]);
        }

        using (journal)
        {
            var run = new Run(this, root, journal);

            // Copies go first, while the one that is kept still lies where the plan saw it.
            foreach (var item in items.OrderBy(item => item.Action == TidyAction.Recycle ? Known(item)?.Original is null ? 1 : 0 : 2))
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    break;
                }

                run.Handle(item);
                progress?.Report(run.Handled);
            }

            journal.TryFlush();
            run.RemoveUnusedFolders();
            return new TidyOutcome(journal.Id, run.Moved, run.Recycled, run.Failures);
        }
    }

    private Suggested? Known(TidyItem item)
    {
        try
        {
            return _suggested.GetValueOrDefault(Path.GetFullPath(item.SourcePath));
        }
        catch (Exception e) when (e is ArgumentException or IOException or NotSupportedException)
        {
            return null;
        }
    }

    private UndoOutcome Undo(string journalId, CancellationToken cancellationToken)
    {
        if (JournalFile.Read(_paths.JournalFolder, journalId) is not { } journal)
        {
            return new UndoOutcome(0, [new TidyFailure("", Say("Oprydningen findes ikke længere på listen.", "The tidy-up is no longer on the list."))]);
        }

        if (journal.Undone)
        {
            return new UndoOutcome(0, [new TidyFailure(journal.Root, Say("Oprydningen er allerede fortrudt.", "The tidy-up has already been undone."))]);
        }

        if (!Directory.Exists(journal.Root))
        {
            return new UndoOutcome(0, [new TidyFailure(journal.Root, Say(
                "Mappen er der ikke lige nu. Prøv igen, når den er tilbage.",
                "The folder is not there right now. Try again when it is back."))]);
        }

        var restored = 0;
        var messages = new List<TidyFailure>();
        var realRoot = NativeFiles.RealPath(journal.Root);
        var open = false;
        try
        {
            using var log = JournalFile.Append(_paths.JournalFolder, journal.Id, OpenJournal);
            var waiting = journal.Entries.Where(entry => !entry.Closed).Select(entry => (Entry: entry, entry.Fate)).Where(item => item.Fate != Fate.NotMoved);
            foreach (var (entry, fate) in waiting.Reverse())
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    open = true;
                    break;
                }

                if (entry.IsRecycle)
                {
                    messages.Add(new TidyFailure(entry.From, fate == Fate.Moved ? TidyMessages.InTheBin : TidyMessages.MaybeInTheBin));
                    continue;
                }

                if (fate == Fate.Unknown)
                {
                    open = true;
                    messages.Add(new TidyFailure(entry.To, TidyMessages.MaybeMoved(FolderOf(entry))));
                    continue;
                }

                try
                {
                    var (isDone, isBack, message) = PutBack(entry, journal.Root, realRoot, log);
                    restored += isBack ? 1 : 0;
                    open |= !isDone;
                    if (isDone)
                    {
                        log.TryWrite(new JournalLine(JournalFile.Closed, entry.Number));
                    }

                    if (message is not null)
                    {
                        messages.Add(message);
                    }
                }
                catch (Exception e) when (e is not OutOfMemoryException)
                {
                    open = true;
                    messages.Add(new TidyFailure(entry.To, TidyMessages.Explain(e, entry.To, Say(
                        "Filen kunne ikke flyttes tilbage. Prøv at fortryde igen om lidt.",
                        "The file could not be moved back. Try to undo again in a moment."))));
                }
            }

            foreach (var folder in journal.Folders.Where(FolderNames.IsUsable).Select(name => Path.Combine(journal.Root, name)))
            {
                if (LooseFiles.IsDirectlyIn(folder, realRoot))
                {
                    RemoveIfEmpty(folder);
                }
            }

            if (!open)
            {
                log.Write(new JournalLine(JournalFile.Undone), toDisk: true);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            messages.Add(new TidyFailure(journal.Root, Say("Listen over oprydningen kunne ikke opdateres. Prøv igen.", "The list of the tidy-up could not be updated. Try again.")));
        }

        return new UndoOutcome(restored, messages);
    }

    private static string FolderOf(JournalEntry entry) => Path.GetFileName(Path.GetDirectoryName(entry.To)) ?? "";

    /// <summary>Done means that there is nothing more to try for this file.</summary>
    private (bool IsDone, bool IsBack, TidyFailure? Message) PutBack(JournalEntry entry, string root, string realRoot, JournalFile log)
    {
        // The journal is a file like any other, so its paths are checked like any other claim.
        var folder = Path.GetDirectoryName(Path.GetFullPath(entry.To)) ?? "";
        if (!TidyGuard.IsSame(Path.GetDirectoryName(Path.GetFullPath(entry.From)) ?? "", root) || !TidyGuard.IsSame(Path.GetDirectoryName(folder) ?? "", root))
        {
            return (true, false, new TidyFailure(entry.To, Say("Filen ligger uden for mappen, så den er ikke rørt.", "The file is outside the folder, so it has not been touched.")));
        }

        if (entry.IsBackAlready)
        {
            return (true, true, null);
        }

        if (!File.Exists(entry.To))
        {
            // The folder can have got another name, or the files can have been tidied once more. Both can be put right.
            return (false, false, new TidyFailure(entry.To, TidyMessages.Missing(FolderOf(entry), Directory.Exists(folder))));
        }

        if (!LooseFiles.IsDirectlyIn(folder, realRoot))
        {
            return (false, false, new TidyFailure(entry.To, Say(
                "Mappen er blevet en henvisning til et andet sted, så filen er ikke rørt.",
                "The folder has become a link to another place, so the file has not been touched.")));
        }

        var name = Path.GetFileName(entry.From);
        var destination = FolderNames.FreePath(root, name);
        if (!TidyGuard.IsSame(destination, entry.From))
        {
            log.Write(new JournalLine(JournalFile.Back, entry.Number, To: destination), toDisk: true);
        }

        _files.Move(entry.To, destination);
        return (true, true, TidyGuard.IsSame(destination, entry.From)
            ? null
            : new TidyFailure(destination, Say(
                $"Der er kommet en anden fil, der hedder {name}, så den her er lagt tilbage som {Path.GetFileName(destination)}.",
                $"There is now another file called {name}, so this one has been put back as {Path.GetFileName(destination)}.")));
    }

    private static void RemoveIfEmpty(string folder)
    {
        try
        {
            if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any())
            {
                Directory.Delete(folder, recursive: false); // Fails when something has landed in it since.
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // An empty folder that stays does no harm.
        }
    }
}
