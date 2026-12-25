using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using Stifinder.Core;
using Stifinder.Core.Model;
using Stifinder.Core.Settings;
using Stifinder.Core.Text;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace Stifinder.Safety.Tests.Toys;

/// <summary>Reads the files once, keeps the masked text in memory and writes it to the data folder. No watching.</summary>
internal sealed partial class ToyIndexer(AppPaths paths, Func<AppSettings> settings) : IIndexControl
{
    private const int MostText = 4 * 1024 * 1024;
    private const int MostPages = 200;
    private const FileAttributes Cloud = FileAttributes.Offline | (FileAttributes)0x00040000 | (FileAttributes)0x00400000;

    private readonly List<FileEntry> _files = [];
    private readonly Dictionary<long, string> _texts = [];
    private Task _work = Task.CompletedTask;

    public int Version => _files.Count;

    public IndexProgress Progress => new(_files.Count, _texts.Count, _texts.Count, !_work.IsCompleted, DateTime.UtcNow);

    public event EventHandler? Changed;

    public Task StartAsync(CancellationToken cancellationToken = default)
    {
        _work = Task.Run(Scan, cancellationToken);
        return Task.CompletedTask;
    }

    public Task RescanAsync(CancellationToken cancellationToken = default) => StartAsync(cancellationToken);

    public Task RebuildAsync(CancellationToken cancellationToken = default) => StartAsync(cancellationToken);

    public Task WaitForIdleAsync(CancellationToken cancellationToken = default) => _work.WaitAsync(cancellationToken);

    public IReadOnlyList<FileEntry> Snapshot() => _files;

    public IReadOnlyDictionary<long, double> SearchContent(IReadOnlyCollection<string> normalizedTerms, int limit = 2000) =>
        _texts.Where(text => normalizedTerms.Any(term => Has(text.Value, term))).Take(limit).ToDictionary(text => text.Key, _ => 1.0);

    public string? GetText(long fileId) => _texts.GetValueOrDefault(fileId);

    public FileEntry? Find(string path) => _files.Find(file => string.Equals(file.Path, path, StringComparison.OrdinalIgnoreCase));

    public async ValueTask DisposeAsync() => await _work;

    private static bool Has(string text, string term)
    {
        var words = string.Join(' ', TextNormalizer.Words(text)) + " ";
        return (" " + words).Contains(" " + term + (term.Length >= 4 ? "" : " "), StringComparison.Ordinal);
    }

    private void Scan()
    {
        _files.Clear();
        _texts.Clear();
        var folders = new Stack<string>(settings().IndexedFolders);
        while (folders.TryPop(out var folder))
        {
            try
            {
                foreach (var entry in new DirectoryInfo(folder).EnumerateFileSystemInfos("*", new EnumerationOptions { AttributesToSkip = FileAttributes.None }))
                {
                    if (entry is FileInfo file)
                    {
                        Add(file);
                    }
                    else if ((entry.Attributes & FileAttributes.ReparsePoint) == 0)
                    {
                        folders.Push(entry.FullName);
                    }
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // The folder went away while it was being read.
            }
        }

        File.WriteAllLines(paths.IndexDatabase, _texts.Values);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void Add(FileInfo file)
    {
        var id = _files.Count + 1;
        var extension = file.Extension.TrimStart('.').ToLowerInvariant();
        var state = ContentState.CloudOnly;
        if ((file.Attributes & Cloud) == 0)
        {
            try
            {
                var text = Text(file.FullName, extension);
                state = text is null ? ContentState.NotApplicable : ContentState.Indexed;
                if (text is not null)
                {
                    _texts[id] = ToyMasker.Mask(text);
                }
            }
            catch (Exception)
            {
                state = ContentState.Failed;
            }
        }

        _files.Add(new FileEntry(id, file.FullName, file.Name, file.DirectoryName!, extension, FileKinds.FromExtension(extension), file.Exists ? file.Length : 0, file.LastWriteTimeUtc, file.CreationTimeUtc, state));
    }

    private static string? Text(string path, string extension) => extension switch
    {
        "pdf" => Pdf(path),
        "docx" or "pptx" or "xlsx" => Office(path, extension),
        "html" or "htm" => Html(Plain(path)),
        "txt" or "md" or "csv" or "json" or "xml" or "log" or "eml" or "cs" or "rtf" => Plain(path),
        _ => null,
    };

    private static string Plain(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var buffer = new byte[Math.Min(stream.Length, MostText)];
        var bytes = buffer.AsSpan(0, stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false));
        if (bytes.StartsWith(Encoding.Unicode.Preamble))
        {
            return Encoding.Unicode.GetString(bytes[2..]);
        }

        if (bytes.StartsWith(Encoding.BigEndianUnicode.Preamble))
        {
            return Encoding.BigEndianUnicode.GetString(bytes[2..]);
        }

        // Text in UTF-16 without a mark at the front has a zero in nearly every second place.
        var sample = bytes[..Math.Min(bytes.Length, 1000)];
        var zeros = sample.Count((byte)0);
        if (zeros > sample.Length * 2 / 5)
        {
            return sample.Length > 1 && sample[0] == 0 ? Encoding.BigEndianUnicode.GetString(bytes) : Encoding.Unicode.GetString(bytes);
        }

        return zeros > 0 ? "" : Encoding.UTF8.GetString(bytes);
    }

    private static string Html(string text)
    {
        text = HiddenHtml().Replace(text, " ");
        text = BlockHtml().Replace(text, "\n");
        return WebUtility.HtmlDecode(AnyHtml().Replace(text, ""));
    }

    private static string Office(string path, string extension)
    {
        using var zip = ZipFile.OpenRead(path);
        var parts = zip.Entries.Where(entry => entry.FullName.EndsWith(".xml", StringComparison.Ordinal) && entry.FullName.Split('/')[0] is "word" or "xl" or "ppt").Take(500).ToList();
        var text = new StringBuilder();
        var shared = new List<string>();
        foreach (var part in parts.OrderBy(part => part.Name != "sharedStrings.xml"))
        {
            using var reader = XmlReader.Create(part.Open(), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 64 * 1024 * 1024 });
            if (part.Name == "sharedStrings.xml")
            {
                while (reader.Read())
                {
                    if (reader is { NodeType: XmlNodeType.Element, LocalName: "si" })
                    {
                        shared.Add("");
                    }
                    else if (reader.NodeType is XmlNodeType.Text or XmlNodeType.SignificantWhitespace && shared.Count > 0)
                    {
                        shared[^1] += reader.Value;
                    }
                }

                continue;
            }

            var isShared = false;
            var inText = false;
            var buffer = new char[4096];
            while (text.Length < MostText && reader.Read())
            {
                switch (reader.NodeType)
                {
                    case XmlNodeType.Element:
                        inText = reader.LocalName is "t" or "v";
                        isShared = reader.LocalName == "c" ? reader.GetAttribute("t") == "s" : isShared;
                        text.Append(reader.LocalName switch { "noBreakHyphen" => "-", "tab" => "\t", "br" => "\n", _ => "" });
                        break;
                    case XmlNodeType.Text or XmlNodeType.SignificantWhitespace when inText:
                        // In pieces, because one text can be larger than the memory.
                        if (extension == "xlsx" && isShared)
                        {
                            text.Append(shared[int.Parse(reader.Value, null)]);
                            break;
                        }

                        for (int read; text.Length < MostText && (read = reader.ReadValueChunk(buffer, 0, buffer.Length)) > 0;)
                        {
                            text.Append(buffer, 0, read);
                        }

                        break;
                    case XmlNodeType.EndElement when reader.LocalName is "p" or "c" or "row":
                        text.Append(reader.LocalName == "c" ? " ; " : "\n");
                        break;
                }
            }

            text.Append('\n');
        }

        return text.ToString();
    }

    private static string Pdf(string path)
    {
        using var document = PdfDocument.Open(path);
        var text = new StringBuilder();
        foreach (var page in document.GetPages().Take(MostPages))
        {
            Letter? last = null;
            foreach (var letter in page.Letters)
            {
                if (last is not null)
                {
                    var newLine = Math.Abs(letter.StartBaseLine.Y - last.StartBaseLine.Y) > 2;
                    text.Append(newLine ? "\n" : letter.StartBaseLine.X - last.EndBaseLine.X > 1.5 ? " " : "");
                }

                text.Append(letter.Value);
                last = letter;
            }

            text.Append('\n');
        }

        return text.ToString();
    }

    [GeneratedRegex("<(script|style)[^>]*>.*?</\\1>|<!--.*?-->", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex HiddenHtml();

    [GeneratedRegex("</?(p|div|br|tr|td|th|li|h[1-6]|table|body|title|head)\\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex BlockHtml();

    [GeneratedRegex("<[^>]*>")]
    private static partial Regex AnyHtml();
}
