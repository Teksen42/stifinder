using System.Collections.Frozen;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Stifinder.Core.Model;

namespace Stifinder.Core.Indexing;

/// <summary>How the text in a file is found.</summary>
internal enum FileReader
{
    None,
    Pdf,
    Word,
    Slides,
    Spreadsheet,
    OpenDocument,
    Epub,
    Rtf,
    Html,
    Mail,
    Notebook,
    Table,
    Plain,
    Code,

    /// <summary>Needs text recognition. See <see cref="PictureText"/>.</summary>
    Picture,
}

internal sealed record ReadLimits
{
    public int MaxCharacters { get; init; } = 400_000;

    public int MaxPdfPages { get; init; } = 300;

    /// <summary>Text recognition takes about a second a page.</summary>
    public int MaxScannedPages { get; init; } = 15;

    /// <summary>After this a long document is stored with the pages read so far. Shorter than the time after which a file is given up on.</summary>
    public TimeSpan EnoughTime { get; init; } = TimeSpan.FromSeconds(20);

    public long MaxUnpackedBytes { get; init; } = 150L * 1024 * 1024;
}

internal sealed record FileTextResult(MaskedText Masked, bool LooksScanned)
{
    public string Text => Masked.Value;

    public bool HasText => Masked.HasContent;
}

/// <summary>Reads the text in one file. Throws when the file is broken; the caller decides what that means.</summary>
internal static partial class FileText
{
    private const long Megabyte = 1024 * 1024;

    private static readonly FrozenDictionary<string, FileReader> ByExtension = new Dictionary<string, FileReader>
    {
        ["pdf"] = FileReader.Pdf,
        ["docx"] = FileReader.Word,
        ["docm"] = FileReader.Word,
        ["dotx"] = FileReader.Word,
        ["pptx"] = FileReader.Slides,
        ["pptm"] = FileReader.Slides,
        ["potx"] = FileReader.Slides,
        ["xlsx"] = FileReader.Spreadsheet,
        ["xlsm"] = FileReader.Spreadsheet,
        ["xltx"] = FileReader.Spreadsheet,
        ["odt"] = FileReader.OpenDocument,
        ["ods"] = FileReader.OpenDocument,
        ["odp"] = FileReader.OpenDocument,
        ["epub"] = FileReader.Epub,
        ["rtf"] = FileReader.Rtf,
        ["html"] = FileReader.Html,
        ["htm"] = FileReader.Html,
        ["eml"] = FileReader.Mail,
        ["ipynb"] = FileReader.Notebook,
        ["csv"] = FileReader.Table,
        ["tsv"] = FileReader.Table,
        ["txt"] = FileReader.Plain,
        ["md"] = FileReader.Plain,
        ["markdown"] = FileReader.Plain,
        ["log"] = FileReader.Plain,
        ["ics"] = FileReader.Plain,
        ["tex"] = FileReader.Plain,
        ["png"] = FileReader.Picture,
        ["jpg"] = FileReader.Picture,
        ["jpeg"] = FileReader.Picture,
        ["bmp"] = FileReader.Picture,
        ["webp"] = FileReader.Picture,
        ["tif"] = FileReader.Picture,
        ["tiff"] = FileReader.Picture,
        ["heic"] = FileReader.Picture,
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    private static readonly FrozenSet<string> LockFiles =
        ("package-lock.json npm-shrinkwrap.json yarn.lock pnpm-lock.yaml bun.lock composer.lock Cargo.lock poetry.lock uv.lock Pipfile.lock Gemfile.lock " +
        "Podfile.lock pubspec.lock packages.lock.json project.assets.json gradle.lockfile flake.lock .terraform.lock.hcl")
            .Split(' ').ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>Written by programs for programs.</summary>
    private static readonly string[] GeneratedEndings =
        [".min.js", ".min.css", ".min.mjs", ".bundle.js", ".chunk.js", ".chunk.css", ".js.map", ".css.map", ".g.cs", ".g.dart", ".freezed.dart", ".designer.cs", ".snap"];

    public static FileReader ReaderFor(string name)
    {
        if (LockFiles.Contains(name) || GeneratedEndings.Any(ending => name.EndsWith(ending, StringComparison.OrdinalIgnoreCase)))
        {
            return FileReader.None;
        }

        var extension = Path.GetExtension(name).TrimStart('.');
        return ByExtension.TryGetValue(extension, out var reader) ? reader
            : FileKinds.FromExtension(extension) == FileKind.Code ? FileReader.Code
            : FileReader.None;
    }

    /// <summary>Larger files are left with their name only.</summary>
    public static long LargestSize(FileReader reader) => reader switch
    {
        FileReader.Pdf => 60 * Megabyte,
        FileReader.Word or FileReader.Slides or FileReader.OpenDocument or FileReader.Epub => 200 * Megabyte, // mostly pictures, which are not unpacked
        FileReader.Spreadsheet => 60 * Megabyte,
        FileReader.Rtf or FileReader.Mail or FileReader.Notebook => 20 * Megabyte,
        FileReader.Picture => 60 * Megabyte,
        _ => 4 * Megabyte,
    };

    public static FileTextResult Read(string path, FileReader reader, ReadLimits limits, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var into = new TextBuffer(limits.MaxCharacters, cancellationToken);
        var looksScanned = false;
        using var content = Open(path, reader, cancellationToken);
        try
        {
            looksScanned = Read(content, reader, limits, into, cancellationToken);
        }
        catch (TooMuchException)
        {
            // What was read before the limit is still good.
        }

        return new FileTextResult(into.ToMasked(), looksScanned);
    }

    private static bool Read(Stream content, FileReader reader, ReadLimits limits, TextBuffer into, CancellationToken cancellationToken)
    {
        switch (reader)
        {
            case FileReader.Pdf:
                return PdfText.Read(content, limits, into, cancellationToken);
            case FileReader.Word or FileReader.Slides or FileReader.Spreadsheet or FileReader.OpenDocument or FileReader.Epub:
                using (var file = new Unpacker(content, limits.MaxUnpackedBytes, cancellationToken))
                {
                    ReadPacked(file, reader, into);
                }

                break;
            case FileReader.Rtf:
                RtfText.Read(ReadAll(content), into);
                break;
            case FileReader.Mail:
                MailText.Read(ReadAll(content), into);
                break;
            case FileReader.Notebook:
                ReadNotebook(ReadAll(content), into);
                break;
            case FileReader.Html:
                HtmlText.Read(TextDecoder.Decode(ReadAll(content)) ?? "", into);
                break;
            case FileReader.Table:
                into.Append(NineDigitCell().Replace(WithoutData(TextDecoder.Decode(ReadAll(content)), isCode: false), match => CprMasker.RestoreLeadingZero(match.Value)));
                break;
            case FileReader.Plain or FileReader.Code:
                into.Append(WithoutData(TextDecoder.Decode(ReadAll(content)), reader == FileReader.Code));
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(reader));
        }

        return false;
    }

    private static void ReadPacked(Unpacker file, FileReader reader, TextBuffer into)
    {
        switch (reader)
        {
            case FileReader.Word:
                OfficeText.ReadWord(file, into);
                break;
            case FileReader.Slides:
                OfficeText.ReadSlides(file, into);
                break;
            case FileReader.Spreadsheet:
                OfficeText.ReadSpreadsheet(file, into);
                break;
            case FileReader.OpenDocument:
                OfficeText.ReadOpenDocument(file, into);
                break;
            default:
                OfficeText.ReadEpub(file, into);
                break;
        }
    }

    /// <summary>Smaller files are read in one go, so the user's file is only open for a moment.</summary>
    private static GuardedStream Open(string path, FileReader reader, CancellationToken cancellationToken)
    {
        const long ReadAtOnce = 16 * Megabyte;
        var file = SafeOpen.Read(path);
        try
        {
            if (file.Length > LargestSize(reader))
            {
                throw new InvalidDataException("The file has grown.");
            }

            if (file.Length > ReadAtOnce)
            {
                return new GuardedStream(file, cancellationToken);
            }

            using (file)
            {
                return new GuardedStream(new MemoryStream(ReadAll(file), writable: false), cancellationToken);
            }
        }
        catch
        {
            file.Dispose();
            throw;
        }
    }

    private static byte[] ReadAll(Stream stream)
    {
        var content = new byte[stream.Length];
        var read = stream.ReadAtLeast(content, content.Length, throwOnEndOfStream: false);
        return read == content.Length ? content : content[..read];
    }

    /// <summary>
    /// Empty when the file is one enormous line of data. Prose without line breaks is kept, which is told by its spaces.
    /// </summary>
    private static string WithoutData(string? text, bool isCode)
    {
        const int Enormous = 20_000;
        const int LongAverage = 1000;
        const double SpacesInProse = 0.05;
        if (text is null)
        {
            return "";
        }

        if (text.Length < Enormous)
        {
            return text;
        }

        var lines = 0;
        var longest = 0;
        var spacesInLongest = 0;
        foreach (var line in text.AsSpan().EnumerateLines())
        {
            lines++;
            if (line.Length > longest)
            {
                longest = line.Length;
                spacesInLongest = line.Count(' ');
            }
        }

        var isData = isCode
            ? longest >= Enormous || text.Length / lines > LongAverage
            : longest >= Enormous && spacesInLongest < longest * SpacesInProse;
        return isData ? "" : text;
    }

    /// <summary>Source and printed results. The pictures in a notebook are stored as long lines of letters.</summary>
    private static void ReadNotebook(byte[] json, TextBuffer into)
    {
        using var notebook = JsonDocument.Parse(json);
        if (!notebook.RootElement.TryGetProperty("cells", out var cells) || cells.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        foreach (var cell in cells.EnumerateArray())
        {
            AppendLines(cell, "source");
            if (cell.ValueKind == JsonValueKind.Object && cell.TryGetProperty("outputs", out var outputs) && outputs.ValueKind == JsonValueKind.Array)
            {
                foreach (var output in outputs.EnumerateArray())
                {
                    AppendLines(output, "text");
                    if (output.ValueKind == JsonValueKind.Object && output.TryGetProperty("data", out var data))
                    {
                        AppendLines(data, "text/plain");
                    }
                }
            }
        }

        void AppendLines(JsonElement owner, string name)
        {
            if (owner.ValueKind != JsonValueKind.Object || !owner.TryGetProperty(name, out var value))
            {
                return;
            }

            if (value.ValueKind == JsonValueKind.String)
            {
                into.Append(value.GetString());
            }
            else if (value.ValueKind == JsonValueKind.Array)
            {
                foreach (var line in value.EnumerateArray().Where(line => line.ValueKind == JsonValueKind.String))
                {
                    into.Append(line.GetString());
                }
            }

            into.Append('\n');
        }
    }

    [GeneratedRegex("(?<=^|[;,\t\"|])[0-9]{9}(?=$|[;,\t\"|\r])", RegexOptions.Multiline)]
    private static partial Regex NineDigitCell();
}
