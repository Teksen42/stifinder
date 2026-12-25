using System.Collections.Concurrent;
using Stifinder.Core.Model;
using Stifinder.Core.Settings;
using Stifinder.Core.Windows;

namespace Stifinder.Core.Tidy;

/// <summary>
/// Suggests how a messy folder can be sorted, carries out what the user ticks, and undoes it again. Only loose files
/// directly in the folder are touched. Every move is in the journal before it is made.
/// </summary>
public sealed class TidyService : ITidyService, IDisposable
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
            return new TidyPlan(root, [], false, null, "Windows giver ikke lov til at se, hvad der er i mappen.", null);
        }

        if (content.IsEmpty)
        {
            return new TidyPlan(root, [], false, "Mappen er tom.", null, null);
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
                notice = "Claude er ikke slået til eller mangler en nøgle. Forslaget er lavet ud fra navne og filtyper.";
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
                placement.File.CloudOnly ? placement.Reason + ". Ligger kun i OneDrive og flyttes uden at blive hentet" : placement.Reason,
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
            .Select(file => new BinSuggestion(file, $"Installationsfil fra {TidyMessages.Date(file.Modified)}", null))
            .ToList();
        var installers = bin.Select(suggestion => suggestion.File).ToHashSet();
        var copies = await Duplicates.FindAsync(files.Where(file => !installers.Contains(file)), cancellationToken).ConfigureAwait(false);
        bin.AddRange(copies
            .Where(pair => pair.Copy.CanMove)
            .Select(pair => new BinSuggestion(pair.Copy, $"Præcis kopi af {pair.Original.Name}", pair.Original)));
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
            const string Wait = "fra det seneste døgn. Nye filer bliver liggende, til de er et døgn gamle.";
            return loose == 0 ? "Her ser ryddeligt ud. Der ligger ingen løse filer i mappen."
                : recent == 0 ? "Her ser allerede ryddeligt ud. Der er ikke noget, der er værd at flytte."
                : recent == loose && loose > 1 ? $"Alle {TidyMessages.Files(loose)} er {Wait}"
                : $"Der er ikke noget, der er værd at flytte lige nu. {TidyMessages.Files(recent)} er {Wait}";
        }

        var parts = new List<string>();
        if (placements.Count > 0)
        {
            parts.Add($"{TidyMessages.Files(placements.Count)} kan sorteres i {TidyMessages.Folders(placements.Select(placement => placement.Folder).Distinct(StringComparer.OrdinalIgnoreCase).Count())}.");
        }

        if (fromClaude is not null)
        {
            parts.Add(fromClaude);
        }

        if (bin > 0)
        {
            parts.Add($"{TidyMessages.Files(bin)} kan lægges i papirkurven, hvis du selv sætter flueben ved {(bin == 1 ? "den" : "dem")}.");
        }

        var staying = loose - placements.Count - bin;
        if (staying > 0)
        {
            var why = recent == 0 ? "."
                : recent < staying ? $". {TidyMessages.Files(recent)} er fra det seneste døgn."
                : $", fordi {(staying == 1 ? "den" : "de")} er fra det seneste døgn.";
            parts.Add($"{TidyMessages.Files(staying)} bliver liggende{why}");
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
                return "Der er ikke valgt en mappe.";
            }

            root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
            return FolderNames.HasBrokenCharacter(root)
                ? "Der er et tegn i mappens navn, som er gået i stykker. Så ville oprydningen ikke kunne fortrydes. Giv mappen et andet navn først."
                : _guard.Refuse(root) ?? (Directory.Exists(root) ? null : "Mappen findes ikke.");
        }
        catch (Exception e) when (e is ArgumentException or IOException or NotSupportedException or UnauthorizedAccessException)
        {
            return "Stien til mappen kan ikke bruges.";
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
            const string NoJournal = "Listen, som oprydningen kan fortrydes med, kunne ikke gemmes, så intet er flyttet.";
            return new TidyOutcome("", 0, 0, [.. items.Select(item => new TidyFailure(item.SourcePath, NoJournal))]);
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

    /// <summary>One go at carrying out a plan.</summary>
    private sealed class Run(TidyService service, string root, JournalFile journal)
    {
        private readonly string _realRoot = NativeFiles.RealPath(root);
        private readonly List<string> _made = [];

        public int Handled { get; private set; }

        public int Moved { get; private set; }

        public int Recycled { get; private set; }

        public List<TidyFailure> Failures { get; } = [];

        public void Handle(TidyItem item)
        {
            Handled++;
            try
            {
                var problem = Problem(item, out var file) ?? (item.Action == TidyAction.Recycle ? Recycle(item, file!) : Move(item, file!));
                if (problem is not null)
                {
                    Failures.Add(new TidyFailure(item.SourcePath, problem));
                }
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                // One file must not stop the rest, whatever Windows or OneDrive comes up with.
                Failures.Add(new TidyFailure(item.SourcePath, TidyMessages.Explain(e, item.SourcePath, "Filen kunne ikke flyttes.")));
            }
        }

        /// <summary>Folders that were made for files that could not be moved after all.</summary>
        public void RemoveUnusedFolders()
        {
            foreach (var folder in _made)
            {
                RemoveIfEmpty(folder);
            }
        }

        /// <summary>Everything the plan was built on is looked at again, because time has passed while the user read it.</summary>
        private string? Problem(TidyItem item, out FileInfo? file)
        {
            file = null;
            var path = Path.GetFullPath(item.SourcePath);
            if (!TidyGuard.IsSame(Path.GetDirectoryName(path) ?? "", root) || Path.GetFileName(path) != Path.GetFileName(item.SourcePath))
            {
                return "Filen ligger ikke direkte i mappen, så den er ikke rørt.";
            }

            if (Directory.Exists(path))
            {
                return "Det er en mappe og ikke en fil, så den er ikke rørt.";
            }

            file = new FileInfo(path);
            if (!file.Exists)
            {
                return TidyMessages.Gone;
            }

            if (file.LinkTarget is not null)
            {
                return "Filen er en henvisning til et andet sted, så den er ikke rørt.";
            }

            if (FolderNames.HasBrokenCharacter(file.Name))
            {
                return "Der er et tegn i filens navn, som er gået i stykker. Så ville flytningen ikke kunne fortrydes, og derfor er filen blevet liggende.";
            }

            return service._suggested.TryGetValue(path, out var then) && (then.Size != file.Length || then.ModifiedUtc != file.LastWriteTimeUtc)
                ? "Filen er ændret, siden forslaget blev lavet, så den er blevet liggende."
                : null;
        }

        private string? Move(TidyItem item, FileInfo file)
        {
            if (!FolderNames.IsUsable(item.TargetFolder))
            {
                return "Mappenavnet kan ikke bruges, så filen er blevet liggende.";
            }

            var target = Path.Combine(root, item.TargetFolder!);
            if (File.Exists(target))
            {
                return $"Der ligger en fil, der hedder {item.TargetFolder}, så mappen kan ikke laves.";
            }

            if (!Directory.Exists(target))
            {
                journal.Write(new JournalLine(JournalFile.Folder, Folder: item.TargetFolder), toDisk: true);
                Directory.CreateDirectory(target);
                _made.Add(target);
            }

            if (!LooseFiles.IsDirectlyIn(target, _realRoot))
            {
                return $"Mappen {item.TargetFolder} er en henvisning til et andet sted, så filen er blevet liggende.";
            }

            for (var attempt = 1; ; attempt++)
            {
                var destination = FolderNames.FreePath(target, file.Name);
                if (destination.Length > LongestForOtherPrograms && file.FullName.Length <= LongestForOtherPrograms)
                {
                    return "Navnet på filen og mapperne bliver for langt til Windows, så filen er blevet liggende. Giv filen et kortere navn først.";
                }

                journal.Write(Line(JournalFile.Move, file, destination), toDisk: true);
                try
                {
                    service._files.Move(file.FullName, destination);
                }
                catch (IOException) when (attempt < 5 && File.Exists(file.FullName) && Path.Exists(destination))
                {
                    continue; // Somebody took the name in the meantime. The next line in the journal replaces this one.
                }
                catch (Exception e) when (e is not OutOfMemoryException)
                {
                    return Failed(
                        file,
                        e,
                        "Filen kunne ikke flyttes og er blevet liggende.",
                        $"Filen er der ikke længere, men Windows bekræftede ikke, at den blev flyttet. Kig efter den i {item.TargetFolder}.");
                }

                journal.TryWrite(new JournalLine(JournalFile.Done, Handled));
                Moved++;
                return null;
            }
        }

        private string? Recycle(TidyItem item, FileInfo file)
        {
            if (LooseFiles.IsCloudOnly(file.Attributes))
            {
                return "Filen ligger kun i OneDrive og ville blive slettet uden om papirkurven, så den er blevet liggende.";
            }

            if (service.Known(item)?.Original is { } original && !IsUnchanged(original))
            {
                return $"{original.Name} er ændret eller væk, så det her kan være den eneste kopi. Den er blevet liggende.";
            }

            journal.Write(Line(JournalFile.Recycle, file, null), toDisk: true);
            try
            {
                service._files.Recycle(file.FullName);
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                return Failed(
                    file,
                    e,
                    "Filen kunne ikke lægges i papirkurven og er blevet liggende.",
                    "Filen er der ikke længere, men Windows bekræftede ikke, at den kom i papirkurven. Kig efter den der.");
            }

            journal.TryWrite(new JournalLine(JournalFile.Done, Handled));
            Recycled++;
            return null;
        }

        private JournalLine Line(string type, FileInfo file, string? destination) =>
            new(type, Handled, file.FullName, destination, file.Length, ModifiedUtc: file.LastWriteTimeUtc, CreatedUtc: file.CreationTimeUtc);

        /// <summary>
        /// When the file is gone the journal has to stay in doubt, and the undo finds out. Even a file with the right name
        /// in the right folder does not count here: another Stifinder can have moved it, and it is in that one's journal.
        /// </summary>
        private string Failed(FileInfo file, Exception exception, string left, string gone)
        {
            if (!WasNeverTouched(exception, file.FullName))
            {
                return gone;
            }

            journal.TryWrite(new JournalLine(JournalFile.Failed, Handled));
            return File.Exists(file.FullName) ? TidyMessages.Explain(exception, file.FullName, left) : TidyMessages.Gone;
        }

        /// <summary>True when the file is still there, or when somebody else took it first: another Stifinder can be tidying the same folder.</summary>
        private static bool WasNeverTouched(Exception exception, string path) =>
            File.Exists(path) || exception is FileNotFoundException || FileErrors.IsTaken(exception);

        private static bool IsUnchanged(LooseFile file) =>
            new FileInfo(file.Path) is { Exists: true } now && now.Length == file.Size && now.LastWriteTimeUtc == file.ModifiedUtc;
    }

    private UndoOutcome Undo(string journalId, CancellationToken cancellationToken)
    {
        if (JournalFile.Read(_paths.JournalFolder, journalId) is not { } journal)
        {
            return new UndoOutcome(0, [new TidyFailure("", "Oprydningen findes ikke længere på listen.")]);
        }

        if (journal.Undone)
        {
            return new UndoOutcome(0, [new TidyFailure(journal.Root, "Oprydningen er allerede fortrudt.")]);
        }

        if (!Directory.Exists(journal.Root))
        {
            return new UndoOutcome(0, [new TidyFailure(journal.Root, "Mappen er der ikke lige nu. Prøv igen, når den er tilbage.")]);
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
                    messages.Add(new TidyFailure(entry.To, TidyMessages.Explain(e, entry.To, "Filen kunne ikke flyttes tilbage. Prøv at fortryde igen om lidt.")));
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
            messages.Add(new TidyFailure(journal.Root, "Listen over oprydningen kunne ikke opdateres. Prøv igen."));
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
            return (true, false, new TidyFailure(entry.To, "Filen ligger uden for mappen, så den er ikke rørt."));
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
            return (false, false, new TidyFailure(entry.To, "Mappen er blevet en henvisning til et andet sted, så filen er ikke rørt."));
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
            : new TidyFailure(destination, $"Der er kommet en anden fil, der hedder {name}, så den her er lagt tilbage som {Path.GetFileName(destination)}."));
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
