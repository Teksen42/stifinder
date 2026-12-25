using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Stifinder.Core.Model;

namespace Stifinder.Core.Search;

[Flags]
internal enum EntryTraits : byte
{
    None = 0,

    /// <summary>Below the top of a folder with code.</summary>
    InProject = 1,

    /// <summary>Downloaded packages and build output. Nobody looks for these by name.</summary>
    Generated = 2,

    /// <summary>Pictures, icons and the like that belong to a program or a website.</summary>
    Asset = 4,
}

/// <summary>A folder in the path of at least one entry. Parents always come before their children in the list.</summary>
internal sealed class FolderNode(string name, int parent, IReadOnlyList<string> words)
{
    public string Name { get; } = name;

    public int Parent { get; } = parent;

    public IReadOnlyList<string> Words { get; } = words;

    public string Plain { get; } = string.Join(' ', words);

    public bool IsProject { get; set; }

    /// <summary>
    /// True for folders that hold about everything, such as C:\\Users\\navn. Being in one says nothing about a file,
    /// so its name is not searched.
    /// </summary>
    public bool HoldsAll { get; set; }

    /// <summary>Entries here and in all folders below.</summary>
    public int EntryCount { get; set; }

    public EntryTraits Traits { get; set; }
}

/// <summary>
/// Everything about names and folders that can be worked out before a question is asked. It does not change once it
/// is built, so any number of searches can use it at the same time.
/// All different words are kept in one long text, which makes finding a word, or a part of one, very fast.
/// </summary>
internal sealed partial class NameIndex
{
    private readonly string _words; // "\nfirst\nsecond\n"
    private readonly int[] _starts;
    private readonly int[] _entryPostings;
    private readonly int[] _entryPostingStarts;
    private readonly int[] _folderPostings;
    private readonly int[] _folderPostingStarts;
    private readonly Dictionary<string, int> _folderIds;

    private NameIndex(
        IReadOnlyList<FileEntry> entries, int version, NameDocument[] documents, FolderNode[] folders, int[] folderOf, int[] originals,
        Dictionary<long, int> byId, Dictionary<string, int> folderIds, string words, int[] starts, (int[] Starts, int[] Items) entryPostings, (int[] Starts, int[] Items) folderPostings)
    {
        Entries = entries;
        Version = version;
        Documents = documents;
        Folders = folders;
        FolderOf = folderOf;
        Originals = originals;
        Copies = [.. Enumerable.Range(0, originals.Length).Where(entry => originals[entry] >= 0)];
        BrokenNames = [.. Enumerable.Range(0, entries.Count).Where(entry => LostLetters.LooksBroken(entries[entry].Name))];
        BrokenFolders = [.. Enumerable.Range(0, folders.Length).Where(folder => LostLetters.LooksBroken(folders[folder].Name))];
        ById = byId;
        _folderIds = folderIds;
        _words = words;
        _starts = starts;
        (_entryPostingStarts, _entryPostings) = entryPostings;
        (_folderPostingStarts, _folderPostings) = folderPostings;
    }

    /// <summary>The same names, but the sizes, dates or texts of the files have changed.</summary>
    private NameIndex(NameIndex before, IReadOnlyList<FileEntry> entries, int version)
    {
        Entries = entries;
        Version = version;
        Documents = before.Documents;
        Folders = before.Folders;
        FolderOf = before.FolderOf;
        Originals = before.Originals;
        Copies = before.Copies;
        BrokenNames = before.BrokenNames;
        BrokenFolders = before.BrokenFolders;
        ById = before.ById;
        _folderIds = before._folderIds;
        _words = before._words;
        _starts = before._starts;
        _entryPostings = before._entryPostings;
        _entryPostingStarts = before._entryPostingStarts;
        _folderPostings = before._folderPostings;
        _folderPostingStarts = before._folderPostingStarts;
    }

    public IReadOnlyList<FileEntry> Entries { get; }

    public int Version { get; }

    public NameDocument[] Documents { get; }

    public FolderNode[] Folders { get; }

    /// <summary>For each entry, the folder it lies in.</summary>
    public int[] FolderOf { get; }

    /// <summary>For each entry, the entry it is a copy of by name, or -1.</summary>
    public int[] Originals { get; }

    /// <summary>The entries that have an original.</summary>
    public int[] Copies { get; }

    /// <summary>The entries whose names have been read in the wrong alphabet, such as "LÃ¸n.xlsx".</summary>
    public int[] BrokenNames { get; }

    public int[] BrokenFolders { get; }

    public Dictionary<long, int> ById { get; }

    /// <summary>The bytes of everything in each folder, also in the folders below. Worked out when it is asked for, as sizes change.</summary>
    public long[] FolderSizes()
    {
        var sizes = new long[Folders.Length];
        for (var i = 0; i < Entries.Count; i++)
        {
            sizes[FolderOf[i]] += Entries[i].Size;
        }

        for (var i = sizes.Length - 1; i > 0; i--)
        {
            if (Folders[i].Parent >= 0)
            {
                sizes[Folders[i].Parent] += sizes[i];
            }
        }

        return sizes;
    }

    /// <summary>The folder at a path, or -1 when nothing in the index lies in it.</summary>
    public int FolderAt(string path) => _folderIds.GetValueOrDefault(path, -1);

    public int WordCount => _starts.Length - 1;

    public ReadOnlySpan<char> Word(int id) => _words.AsSpan(_starts[id], _starts[id + 1] - _starts[id] - 1);

    public ReadOnlySpan<int> EntriesWith(int word) => _entryPostings.AsSpan(_entryPostingStarts[word].._entryPostingStarts[word + 1]);

    public ReadOnlySpan<int> FoldersWith(int word) => _folderPostings.AsSpan(_folderPostingStarts[word].._folderPostingStarts[word + 1]);

    /// <summary>Calls <paramref name="found"/> with every word that contains <paramref name="term"/>, and where in the word it is.</summary>
    public void FindContaining(string term, Action<int, int> found)
    {
        for (var from = 0; from < _words.Length;)
        {
            var at = _words.AsSpan(from).IndexOf(term);
            if (at < 0)
            {
                return;
            }

            at += from;
            var word = Array.BinarySearch(_starts, at);
            word = word < 0 ? ~word - 1 : word;
            found(word, at - _starts[word]);
            from = at + 1;
        }
    }

    /// <summary>What a name says, worked out once per file and reused as long as the path is the same.</summary>
    /// <param name="PartCount">How many words the name has, without the ones that only join the others.</param>
    internal sealed record NameDocument(string Path, int[] Words, int PartCount, NameDate Date, string? CopyOf);

    /// <summary>Builds indexes one after the other and reuses all it can from the one before. Not for use by several threads at once.</summary>
    internal sealed class Builder
    {
        /// <summary>The words that only join others in a name. "Kontrakt to" and "Budget a" are something else.</summary>
        private static readonly HashSet<string> Connecting = new("og i til fra for af med om ved paa the of and from with in on".Split(' '), StringComparer.Ordinal);

        private static readonly HashSet<string> GeneratedFolders = new(
            "node_modules bin obj target build dist out .git .gradle .idea .vs .vscode .next .nuxt .venv venv env __pycache__ site-packages packages vendor pods .cache .dart_tool coverage .pytest_cache .mypy_cache".Split(' '),
            StringComparer.OrdinalIgnoreCase);

        private static readonly HashSet<string> AssetFolders = new(
            "assets asset public static res resources drawable mipmap icons img images fonts wwwroot".Split(' '), StringComparer.OrdinalIgnoreCase);

        private static readonly HashSet<string> ProjectFiles = new(
            "package.json pom.xml build.gradle build.gradle.kts settings.gradle settings.gradle.kts cargo.toml go.mod pyproject.toml requirements.txt setup.py composer.json gemfile makefile cmakelists.txt pubspec.yaml .gitignore docker-compose.yml dockerfile tsconfig.json".Split(' '),
            StringComparer.OrdinalIgnoreCase);

        private static readonly HashSet<string> ProjectExtensions = new("sln slnx csproj fsproj vcxproj xcodeproj iml".Split(' '), StringComparer.OrdinalIgnoreCase);

        private readonly List<string> _words = [];
        private readonly Dictionary<string, int> _ids = new(StringComparer.Ordinal);
        private readonly Dictionary<string, IReadOnlyList<string>> _folderWords = new(StringComparer.Ordinal);
        private Dictionary<long, NameDocument> _known = [];
        private NameIndex? _last;
        private string _text = "\n";
        private int[] _starts = [1];

        public NameIndex Build(IReadOnlyList<FileEntry> entries, int version) =>
            _last = _last is not null && HasSameFiles(_last, entries) ? new NameIndex(_last, entries, version) : BuildAll(entries, version);

        /// <summary>True while the indexer only reads texts, which it reports hundreds of times without a name changing.</summary>
        private static bool HasSameFiles(NameIndex last, IReadOnlyList<FileEntry> entries)
        {
            if (last.Entries.Count != entries.Count)
            {
                return false;
            }

            for (var i = 0; i < entries.Count; i++)
            {
                if (!ReferenceEquals(last.Entries[i], entries[i]) &&
                    (last.Entries[i].Id != entries[i].Id || last.Entries[i].Kind != entries[i].Kind || last.Entries[i].Path != entries[i].Path))
                {
                    return false;
                }
            }

            return true;
        }

        private NameIndex BuildAll(IReadOnlyList<FileEntry> entries, int version)
        {
            var documents = new NameDocument[entries.Count];
            var known = new Dictionary<long, NameDocument>(entries.Count);
            var byId = new Dictionary<long, int>(entries.Count);
            var fresh = new List<int>();
            for (var i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                byId[entry.Id] = i;
                if (_known.TryGetValue(entry.Id, out var before) && before.Path == entry.Path)
                {
                    documents[i] = before;
                    known[entry.Id] = before;
                }
                else
                {
                    fresh.Add(i);
                }
            }

            // Someone who asks one question from the command line waits for all of this, so what can be done at the same
            // time is. The folders have nothing to do with the names, and splitting the names can be shared out. Numbering
            // the words cannot.
            FolderNode[] folders = [];
            int[] folderOf = [];
            Dictionary<string, int> folderIds = [];
            Parallel.Invoke(
                () => (folders, folderOf, folderIds) = ReadFolders(entries),
                () =>
                {
                    var names = new (List<NameWord> Words, NameDate Date, string? CopyOf)[fresh.Count];
                    Parallel.For(0, fresh.Count, i => names[i] = Read(entries[fresh[i]]));
                    for (var i = 0; i < fresh.Count; i++)
                    {
                        var entry = entries[fresh[i]];
                        var (words, date, copyOf) = names[i];
                        known[entry.Id] = documents[fresh[i]] = new NameDocument(entry.Path, Ids(words), Math.Max(1, words.Count(word => word.IsPart && !Connecting.Contains(word.Text))), date, copyOf);
                    }
                });

            _known = known;
            var folderWords = Array.ConvertAll(folders, folder => folder.HoldsAll ? [] : folder.Words.Select(Id).Distinct().ToArray());
            int[] originals = [];
            (int[] Starts, int[] Items) entryPostings = default, folderPostings = default;
            Parallel.Invoke(
                JoinWords,
                () => originals = FindOriginals(entries, documents, folderOf),
                () => entryPostings = Postings(documents.Length, i => documents[i].Words),
                () => folderPostings = Postings(folders.Length, i => folderWords[i]));
            return new NameIndex(entries, version, documents, folders, folderOf, originals, byId, folderIds, _text, _starts, entryPostings, folderPostings);
        }

        private static (List<NameWord> Words, NameDate Date, string? CopyOf) Read(FileEntry entry)
        {
            var name = entry.IsFolder ? entry.Name : NameTokenizer.WithoutExtension(entry.Name, entry.Extension);
            var words = NameTokenizer.Tokenize(name);
            string? original = null;
            if ((name.EndsWith(')') || name.Contains("kopi", StringComparison.OrdinalIgnoreCase) || name.Contains("copy", StringComparison.OrdinalIgnoreCase)) &&
                Copy().Match(name) is { Success: true } copy)
            {
                original = (copy.Groups["a"].Value + copy.Groups["b"].Value).Trim();
            }

            return (words, NameDate.Read(words), string.IsNullOrEmpty(original) ? null : original);
        }

        /// <summary>The number of each different word. A name has few, so looking through them is the fastest way to see if one is there.</summary>
        private int[] Ids(List<NameWord> words)
        {
            var ids = new int[words.Count];
            var count = 0;
            foreach (var word in words)
            {
                var id = Id(word.Text);
                if (Array.IndexOf(ids, id, 0, count) < 0)
                {
                    ids[count++] = id;
                }
            }

            return count == ids.Length ? ids : ids[..count];
        }

        private int Id(string word)
        {
            ref var id = ref CollectionsMarshal.GetValueRefOrAddDefault(_ids, word, out var isKnown);
            if (!isKnown)
            {
                id = _words.Count;
                _words.Add(word);
            }

            return id;
        }

        private void JoinWords()
        {
            if (_starts.Length == _words.Count + 1)
            {
                return;
            }

            var text = new StringBuilder("\n", _words.Sum(word => word.Length + 1) + 1);
            _starts = new int[_words.Count + 1];
            for (var i = 0; i < _words.Count; i++)
            {
                _starts[i] = text.Length;
                text.Append(_words[i]).Append('\n');
            }

            _starts[_words.Count] = text.Length;
            _text = text.ToString();
        }

        /// <summary>For each word the items that have it, as one array with the place where each word begins.</summary>
        private (int[] Starts, int[] Items) Postings(int count, Func<int, int[]> wordsOf)
        {
            var starts = new int[_words.Count + 1];
            for (var i = 0; i < count; i++)
            {
                foreach (var word in wordsOf(i))
                {
                    starts[word + 1]++;
                }
            }

            for (var i = 1; i < starts.Length; i++)
            {
                starts[i] += starts[i - 1];
            }

            var next = starts[..^1];
            var items = new int[starts[^1]];
            for (var i = 0; i < count; i++)
            {
                foreach (var word in wordsOf(i))
                {
                    items[next[word]++] = i;
                }
            }

            return (starts, items);
        }

        private IReadOnlyList<string> FolderWords(string name)
        {
            if (!_folderWords.TryGetValue(name, out var words))
            {
                _folderWords[name] = words = [.. NameTokenizer.Tokenize(name).Select(word => word.Text)];
            }

            return words;
        }

        private (FolderNode[] Folders, int[] FolderOf, Dictionary<string, int> Ids) ReadFolders(IReadOnlyList<FileEntry> entries)
        {
            var folders = new List<FolderNode>();
            var ids = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var folderOf = new int[entries.Count];
            for (var i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                // Entries mostly come folder by folder, so the last answer is often the right one.
                folderOf[i] = i > 0 && entry.Directory == entries[i - 1].Directory ? folderOf[i - 1] : Folder(entry.Directory);
                folders[folderOf[i]].EntryCount++;
                if (!entry.IsFolder && (ProjectFiles.Contains(entry.Name) || ProjectExtensions.Contains(entry.Extension)))
                {
                    folders[folderOf[i]].IsProject = true;
                }
                else if (entry.IsFolder && entry.Name.Equals(".git", StringComparison.OrdinalIgnoreCase))
                {
                    folders[folderOf[i]].IsProject = true;
                }
            }

            for (var i = folders.Count - 1; i >= 0; i--)
            {
                if (folders[i].Parent >= 0)
                {
                    folders[folders[i].Parent].EntryCount += folders[i].EntryCount;
                }
            }

            foreach (var folder in folders)
            {
                if (folder.Parent < 0)
                {
                    continue;
                }

                // The two folders above everything the user has, and any other that nearly all files are in.
                folder.HoldsAll = (folders[folder.Parent].Parent < 0 && folder.Name.Equals("Users", StringComparison.OrdinalIgnoreCase)) ||
                    (folders[folder.Parent].HoldsAll && folders[folder.Parent].Name.Equals("Users", StringComparison.OrdinalIgnoreCase)) ||
                    (entries.Count >= 100 && folder.EntryCount > 0.6 * entries.Count);

                var parent = folders[folder.Parent];
                var traits = parent.Traits | (parent.IsProject ? EntryTraits.InProject : EntryTraits.None);
                if (traits.HasFlag(EntryTraits.InProject))
                {
                    // "build" and "public" only mean this inside a folder with code.
                    traits |= GeneratedFolders.Contains(folder.Name) ? EntryTraits.Generated : EntryTraits.None;
                    traits |= AssetFolders.Contains(folder.Name) ? EntryTraits.Asset : EntryTraits.None;
                }
                else if (folder.Name.Equals("node_modules", StringComparison.OrdinalIgnoreCase) || folder.Name.Equals(".git", StringComparison.OrdinalIgnoreCase))
                {
                    traits |= EntryTraits.Generated;
                }

                folder.Traits = traits;
            }

            return ([.. folders], folderOf, ids);

            int Folder(string path)
            {
                if (ids.TryGetValue(path, out var id))
                {
                    return id;
                }

                var parentPath = Path.GetDirectoryName(path);
                var parent = string.IsNullOrEmpty(parentPath) ? -1 : Folder(parentPath);
                var name = parent < 0 ? "" : Path.GetFileName(path);
                id = folders.Count;
                folders.Add(new FolderNode(name, parent, FolderWords(name)));
                ids.Add(path, id);
                return id;
            }
        }

        private static int[] FindOriginals(IReadOnlyList<FileEntry> entries, NameDocument[] documents, int[] folderOf)
        {
            var originals = new int[entries.Count];
            Array.Fill(originals, -1);
            var wanted = new Dictionary<(int Folder, string Name), List<int>>();
            for (var i = 0; i < documents.Length; i++)
            {
                if (documents[i].CopyOf is { } original)
                {
                    var key = Key(i, original);
                    if (!wanted.TryGetValue(key, out var copies))
                    {
                        wanted[key] = copies = [];
                    }

                    copies.Add(i);
                }
            }

            if (wanted.Count == 0)
            {
                return originals;
            }

            for (var i = 0; i < documents.Length; i++)
            {
                foreach (var copy in wanted.GetValueOrDefault(Key(i, NameTokenizer.WithoutExtension(entries[i].Name, entries[i].Extension)), []))
                {
                    originals[copy] = copy == i ? -1 : i;
                }
            }

            return originals;

            (int Folder, string Name) Key(int i, string name) => (folderOf[i], $"{name}.{entries[i].Extension}".ToUpperInvariant());
        }
    }

    [GeneratedRegex(@"^(?:(?<a>.+?)(?: - (?:kopi|copy)(?: ?\(\d+\))?|_(?:kopi|copy)| ?\(\d{1,2}\))|(?:kopi af|copy of) (?<b>.+))$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Copy();
}
