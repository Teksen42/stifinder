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

    private NameIndex(
        IReadOnlyList<FileEntry> entries, int version, NameDocument[] documents, FolderNode[] folders, int[] folderOf, int[] originals,
        Dictionary<long, int> byId, string words, int[] starts, (int[] Starts, int[] Items) entryPostings, (int[] Starts, int[] Items) folderPostings)
    {
        Entries = entries;
        Version = version;
        Documents = documents;
        Folders = folders;
        FolderOf = folderOf;
        Originals = originals;
        ById = byId;
        _words = words;
        _starts = starts;
        (_entryPostingStarts, _entryPostings) = entryPostings;
        (_folderPostingStarts, _folderPostings) = folderPostings;
    }

    public IReadOnlyList<FileEntry> Entries { get; }

    public int Version { get; }

    public NameDocument[] Documents { get; }

    public FolderNode[] Folders { get; }

    /// <summary>For each entry, the folder it lies in.</summary>
    public int[] FolderOf { get; }

    /// <summary>For each entry, the entry it is a copy of by name, or -1.</summary>
    public int[] Originals { get; }

    public Dictionary<long, int> ById { get; }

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
    internal sealed record NameDocument(string Path, int[] Words, int PartCount, NameDate Date, string? CopyOf);

    /// <summary>Builds indexes one after the other and reuses all it can from the one before. Not for use by several threads at once.</summary>
    internal sealed class Builder
    {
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
        private Dictionary<long, NameDocument> _known = [];
        private string _text = "\n";
        private int[] _starts = [1];

        public NameIndex Build(IReadOnlyList<FileEntry> entries, int version)
        {
            var documents = new NameDocument[entries.Count];
            var known = new Dictionary<long, NameDocument>(entries.Count);
            var byId = new Dictionary<long, int>(entries.Count);
            for (var i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                documents[i] = _known.TryGetValue(entry.Id, out var before) && before.Path == entry.Path ? before : Read(entry);
                known[entry.Id] = documents[i];
                byId[entry.Id] = i;
            }

            _known = known;
            var (folders, folderOf) = ReadFolders(entries);
            var folderWords = folders.Select(folder => folder.Words.Select(Id).Distinct().ToArray()).ToArray();
            JoinWords();
            return new NameIndex(
                entries, version, documents, folders, folderOf, FindOriginals(entries, documents, folderOf), byId, _text, _starts,
                Postings(documents.Length, i => documents[i].Words), Postings(folders.Length, i => folderWords[i]));
        }

        private NameDocument Read(FileEntry entry)
        {
            var name = entry.IsFolder ? entry.Name : NameTokenizer.WithoutExtension(entry.Name, entry.Extension);
            var words = NameTokenizer.Tokenize(name);
            var copy = Copy().Match(name);
            var original = copy.Success ? (copy.Groups["a"].Value + copy.Groups["b"].Value).Trim() : null;
            return new NameDocument(
                entry.Path,
                [.. words.Select(word => Id(word.Text)).Distinct()],
                Math.Max(1, words.Count(word => word.IsPart)),
                NameDate.Read(words),
                string.IsNullOrEmpty(original) ? null : original);
        }

        private int Id(string word)
        {
            if (!_ids.TryGetValue(word, out var id))
            {
                id = _words.Count;
                _words.Add(word);
                _ids.Add(word, id);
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

        private static (FolderNode[] Folders, int[] FolderOf) ReadFolders(IReadOnlyList<FileEntry> entries)
        {
            var folders = new List<FolderNode>();
            var ids = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var folderOf = new int[entries.Count];
            for (var i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                folderOf[i] = Folder(entry.Directory);
                if (!entry.IsFolder && (ProjectFiles.Contains(entry.Name) || ProjectExtensions.Contains(entry.Extension)))
                {
                    folders[folderOf[i]].IsProject = true;
                }
                else if (entry.IsFolder && entry.Name.Equals(".git", StringComparison.OrdinalIgnoreCase))
                {
                    folders[folderOf[i]].IsProject = true;
                }
            }

            foreach (var folder in folders)
            {
                if (folder.Parent < 0)
                {
                    continue;
                }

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

            return ([.. folders], folderOf);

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
                folders.Add(new FolderNode(name, parent, [.. NameTokenizer.Tokenize(name).Select(word => word.Text)]));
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
