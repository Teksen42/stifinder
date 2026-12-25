using System.Collections.Concurrent;
using Stifinder.Core.Model;

namespace Stifinder.Core.Indexing;

/// <summary>What the index knows about one file while the program runs. Only changed by <see cref="Catalog"/>, inside its lock.</summary>
internal sealed class IndexedFile(FileEntry entry)
{
    private volatile FileEntry _entry = entry;

    /// <summary>Safe to read from any thread.</summary>
    public FileEntry Entry
    {
        get => _entry;
        set => _entry = value;
    }

    public Recognition Recognition { get; set; }

    public bool RetryWhenSeen { get; set; }

    public int Crashes { get; set; }

    /// <summary>The reading that is under way, or 0.</summary>
    public long Job { get; set; }

    public StoredFile ToStored() => new(
        Entry.Id, Entry.Path, Entry.IsFolder, Entry.Size, Entry.ModifiedUtc, Entry.CreatedUtc, Entry.Content, Recognition, RetryWhenSeen, Crashes);
}

/// <summary>What a comparison with the disk led to.</summary>
internal sealed class CatalogChanges
{
    public List<StoredFile> Saved { get; init; } = [];

    /// <summary>Files that are still there, but whose text must not be found any more.</summary>
    public List<long> Emptied { get; } = [];

    public List<long> Removed { get; } = [];

    public List<ReadingJob> Jobs { get; } = [];

    public bool IsEmpty => Saved.Count == 0 && Removed.Count == 0;
}

/// <summary>How a file came out of being read.</summary>
/// <param name="State">Pending means that text recognition should have a go too.</param>
internal sealed record ReadingAnswer(ContentState State, Recognition Recognition, StoredText? Text, bool RetryWhenSeen = false);

/// <summary>
/// All files and folders in memory. Compares them with what a scan found, and decides what has to be read.
/// </summary>
internal sealed class Catalog
{
    /// <summary>A file the program has stopped at this many times is not read any more until it changes.</summary>
    private const int MostCrashes = 2;

    private readonly Lock _gate = new();
    private readonly ConcurrentDictionary<string, IndexedFile> _byPath = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<long, IndexedFile> _byId = [];
    private readonly int[] _states = new int[Enum.GetValues<ContentState>().Length];
    private int _files;
    private long _lastId;
    private long _lastJob;

    public bool IsEmpty => _byPath.IsEmpty;

    public FileEntry? Find(string path) => _byPath.TryGetValue(path, out var file) ? file.Entry : null;

    public (int Files, int ContentDone, int ContentTotal) Count()
    {
        lock (_gate)
        {
            var done = _states[(int)ContentState.Indexed] + _states[(int)ContentState.Failed];
            return (_files, done, done + _states[(int)ContentState.Pending]);
        }
    }

    /// <summary>A copy in the order the files were found.</summary>
    public FileEntry[] ToArray()
    {
        FileEntry[] entries;
        lock (_gate)
        {
            entries = new FileEntry[_byId.Count];
            var i = 0;
            foreach (var file in _byId.Values)
            {
                entries[i++] = file.Entry;
            }
        }

        Array.Sort(entries, (a, b) => a.Id.CompareTo(b.Id));
        return entries;
    }

    /// <param name="suspects">Files that were being read when the program last stopped.</param>
    /// <returns>The rows of the suspects, which have to be saved before anything is read.</returns>
    public List<StoredFile> Load(IEnumerable<StoredFile> files, IReadOnlySet<long> suspects)
    {
        lock (_gate)
        {
            foreach (var file in _byId.Values.ToList())
            {
                Forget(file);
            }

            var marked = new List<StoredFile>();
            var folders = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var stored in files)
            {
                var directory = Path.GetDirectoryName(stored.Path) ?? "";
                if (!folders.TryAdd(directory, directory))
                {
                    directory = folders[directory]; // one string for all files in the folder
                }

                var entry = NewEntry(stored.Id, stored.Path, Path.GetFileName(stored.Path), directory, stored.IsFolder,
                    stored.Size, stored.ModifiedUtc, stored.CreatedUtc, stored.State);
                var file = new IndexedFile(entry)
                {
                    Recognition = stored.Recognition,
                    RetryWhenSeen = stored.RetryWhenSeen,
                    Crashes = stored.Crashes,
                };
                Remember(file);
                _lastId = Math.Max(_lastId, stored.Id);
                if (suspects.Contains(stored.Id))
                {
                    file.Crashes++;
                    marked.Add(file.ToStored());
                }
            }

            return marked;
        }
    }

    /// <summary>Makes the catalog agree with the disk.</summary>
    /// <param name="found">What is on the disk now.</param>
    /// <param name="shouldBeFound">Tells for a known path whether it is gone when it is not among the found ones.</param>
    /// <param name="renames">Pairs of old and new paths Windows has told about.</param>
    /// <param name="commit">Runs inside the lock, so changes are saved in the order they were made. Must not wait for anything.</param>
    public CatalogChanges Reconcile(
        IReadOnlyList<ScannedItem> found,
        Func<string, bool> shouldBeFound,
        IReadOnlyList<(string Old, string New)> renames,
        bool readPictures,
        Action<CatalogChanges> commit)
    {
        var changes = new CatalogChanges();
        lock (_gate)
        {
            var seen = new HashSet<string>(found.Count, StringComparer.OrdinalIgnoreCase);
            var added = new HashSet<ScannedItem>(ReferenceEqualityComparer.Instance);
            foreach (var item in found)
            {
                if (!seen.Add(item.Path))
                {
                    continue;
                }

                if (_byPath.TryGetValue(item.Path, out var file))
                {
                    if (file.Entry.IsFolder == item.IsFolder)
                    {
                        Update(file, item, readPictures, changes);
                        continue;
                    }

                    Remove(file, changes); // a folder has taken the place of a file, or the other way round
                }

                added.Add(item);
            }

            var gone = _byId.Values.Where(file => !seen.Contains(file.Entry.Path) && shouldBeFound(file.Entry.Path)).ToHashSet();
            foreach (var (file, item) in MoveFinder.TakePairs(gone, added, renames))
            {
                Update(file, item, readPictures, changes);
            }

            foreach (var file in gone)
            {
                Remove(file, changes);
            }

            foreach (var item in added)
            {
                Add(item, readPictures, changes);
            }

            commit(changes);
        }

        return changes;
    }

    /// <summary>Forgets what has been read, but not the files, so they keep their ids.</summary>
    public void ForgetContent(Action<CatalogChanges> commit)
    {
        lock (_gate)
        {
            foreach (var file in _byId.Values)
            {
                file.Recognition = Recognition.None;
                file.RetryWhenSeen = false;
                file.Crashes = 0;
                file.Job = 0;
                SetEntry(file, file.Entry with { Content = ContentState.NotApplicable });
            }

            commit(new CatalogChanges { Saved = [.. _byId.Values.Select(file => file.ToStored())] });
        }
    }

    public bool IsWanted(ReadingJob job)
    {
        lock (_gate)
        {
            return _byId.TryGetValue(job.FileId, out var file) && file.Job == job.Number;
        }
    }

    /// <summary>The row to save for an answer, or null when the file has changed or gone since the job was made.</summary>
    public StoredFile? Preview(ReadingJob job, ReadingAnswer answer)
    {
        lock (_gate)
        {
            return _byId.TryGetValue(job.FileId, out var file) && file.Job == job.Number
                ? file.ToStored() with { State = answer.State, Recognition = answer.Recognition, RetryWhenSeen = answer.RetryWhenSeen, Crashes = 0 }
                : null;
        }
    }

    /// <summary>Takes the answer in, after it has been saved. Returns the next job when text recognition should have a go too.</summary>
    public ReadingJob? Accept(ReadingJob job, ReadingAnswer answer)
    {
        lock (_gate)
        {
            if (!_byId.TryGetValue(job.FileId, out var file) || file.Job != job.Number)
            {
                return null;
            }

            file.Job = 0;
            file.Recognition = answer.Recognition;
            file.RetryWhenSeen = answer.RetryWhenSeen;
            file.Crashes = 0;
            SetEntry(file, file.Entry with { Content = answer.State });
            return answer.State == ContentState.Pending ? NewJob(file) : null;
        }
    }

    private void Add(ScannedItem item, bool readPictures, CatalogChanges changes)
    {
        var (state, recognition) = Decide(item, null, readPictures);
        var file = new IndexedFile(NewEntry(++_lastId, item.Path, item.Name, item.Directory, item.IsFolder, item.Size, item.ModifiedUtc, item.CreatedUtc, state))
        {
            Recognition = recognition,
        };
        Remember(file);
        changes.Saved.Add(file.ToStored());
        if (state == ContentState.Pending)
        {
            changes.Jobs.Add(NewJob(file));
        }
    }

    private void Update(IndexedFile file, ScannedItem item, bool readPictures, CatalogChanges changes)
    {
        var old = file.Entry;
        var isMoved = !old.Path.Equals(item.Path, StringComparison.Ordinal);
        var isSame = old.Size == item.Size && old.ModifiedUtc == item.ModifiedUtc && !file.RetryWhenSeen &&
            (!isMoved || FileText.ReaderFor(old.Name) == FileText.ReaderFor(item.Name));
        var (state, recognition) = Decide(item, isSame ? file : null, readPictures);
        var crashes = isSame ? file.Crashes : 0;
        if (state == ContentState.Pending && crashes >= MostCrashes)
        {
            state = ContentState.Failed;
        }

        var hadText = old.Content is ContentState.Indexed or ContentState.Pending;
        var hasChanged = isMoved || old.Size != item.Size || old.ModifiedUtc != item.ModifiedUtc || old.CreatedUtc != item.CreatedUtc ||
            old.Content != state || file.Recognition != recognition || file.RetryWhenSeen || file.Crashes != crashes;
        if (hasChanged)
        {
            if (isMoved)
            {
                _byPath.TryRemove(old.Path, out _);
            }

            file.Recognition = recognition;
            file.RetryWhenSeen = false;
            file.Crashes = crashes;
            SetEntry(file, isMoved
                ? NewEntry(old.Id, item.Path, item.Name, item.Directory, item.IsFolder, item.Size, item.ModifiedUtc, item.CreatedUtc, state)
                : old with { Size = item.Size, ModifiedUtc = item.ModifiedUtc, CreatedUtc = item.CreatedUtc, Content = state });
            if (isMoved)
            {
                _byPath[item.Path] = file;
            }

            changes.Saved.Add(file.ToStored());
            if (hadText && state is not (ContentState.Pending or ContentState.Indexed))
            {
                changes.Emptied.Add(old.Id);
            }
        }

        if (state != ContentState.Pending)
        {
            file.Job = 0;
        }
        else if (file.Job == 0 || !isSame || isMoved)
        {
            changes.Jobs.Add(NewJob(file));
        }
    }

    /// <summary>What should happen to the text of a file.</summary>
    /// <param name="known">What we know about it already, or null when it is new or has changed.</param>
    private static (ContentState State, Recognition Recognition) Decide(ScannedItem item, IndexedFile? known, bool readPictures)
    {
        if (item.IsFolder)
        {
            return (ContentState.NotApplicable, Recognition.None);
        }

        if (item.IsCloudOnly)
        {
            return (ContentState.CloudOnly, Recognition.None);
        }

        var reader = FileText.ReaderFor(item.Name);
        var state = known?.Entry.Content;
        var recognition = known?.Recognition ?? Recognition.None;
        if (reader == FileReader.None)
        {
            return (ContentState.NotApplicable, Recognition.None);
        }

        if (reader == FileReader.Picture && (!readPictures || item.InProject) && state is not ContentState.Indexed)
        {
            return (ContentState.NotApplicable, Recognition.None);
        }

        if (item.Size > FileText.LargestSize(reader))
        {
            return (ContentState.TooLarge, Recognition.None);
        }

        switch (state)
        {
            case ContentState.Indexed when recognition == Recognition.Wanted && readPictures:
                return (ContentState.Pending, Recognition.Wanted); // a scanned PDF, and reading pictures has been switched on
            case ContentState.Pending when recognition == Recognition.Wanted && !readPictures:
                return (ContentState.Indexed, Recognition.Wanted);
            case ContentState.Pending or ContentState.Indexed or ContentState.Failed:
                return (state.Value, recognition);
            case ContentState.NotApplicable when recognition == Recognition.Done:
                return (state.Value, recognition); // tried once, and Windows cannot open that kind
            default:
                return (ContentState.Pending, reader == FileReader.Picture ? Recognition.Wanted : Recognition.None);
        }
    }

    private void Remove(IndexedFile file, CatalogChanges changes)
    {
        Forget(file);
        changes.Removed.Add(file.Entry.Id);
    }

    private ReadingJob NewJob(IndexedFile file)
    {
        file.Job = ++_lastJob;
        var entry = file.Entry;
        return new ReadingJob(file.Job, entry.Id, entry.Path, FileText.ReaderFor(entry.Name), entry.ModifiedUtc, file.Recognition == Recognition.Wanted, file.Crashes > 0);
    }

    private void Remember(IndexedFile file)
    {
        _byPath[file.Entry.Path] = file;
        _byId[file.Entry.Id] = file;
        Tally(file.Entry, 1);
    }

    private void Forget(IndexedFile file)
    {
        _byPath.TryRemove(file.Entry.Path, out _);
        _byId.Remove(file.Entry.Id);
        file.Job = 0;
        Tally(file.Entry, -1);
    }

    private void SetEntry(IndexedFile file, FileEntry entry)
    {
        Tally(file.Entry, -1);
        file.Entry = entry;
        Tally(entry, 1);
    }

    private void Tally(FileEntry entry, int change)
    {
        _states[(int)entry.Content] += change;
        _files += entry.IsFolder ? 0 : change;
    }

    private static FileEntry NewEntry(
        long id, string path, string name, string directory, bool isFolder, long size, DateTime modifiedUtc, DateTime createdUtc, ContentState state)
    {
        var extension = isFolder ? "" : Path.GetExtension(name).TrimStart('.').ToLowerInvariant();
        return new FileEntry(id, path, name, directory, extension, isFolder ? FileKind.Folder : FileKinds.FromExtension(extension), size, modifiedUtc, createdUtc, state);
    }
}
