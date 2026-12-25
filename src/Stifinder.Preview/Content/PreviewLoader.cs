using System.ComponentModel;
using System.IO;
using Stifinder.Core.Drawing;
using Stifinder.Core.Model;
using Stifinder.Preview.Files;
using Stifinder.Preview.Readers;

namespace Stifinder.Preview.Content;

/// <summary>Reads what is needed to show a file. Runs off the UI thread and lets go of the file before it returns.</summary>
/// <param name="drawing">Draws what Windows itself has to read, in a process of its own.</param>
internal sealed class PreviewLoader(IPreviewFiles files, DrawingHost drawing)
{
    public const int MostZipItems = 2000;
    private const int MostText = 200 * 1024;
    private const int MostFolderItems = 200_000;
    private const string BrokenMessage = "Filen kan ikke vises. Den er måske ødelagt.";
    private static readonly TimeSpan LongestFolderScan = TimeSpan.FromSeconds(3);

    /// <summary>Only throws when it is cancelled. Everything else that can go wrong becomes a message.</summary>
    public async Task<PreviewContent> LoadAsync(PreviewItem item, PreviewSize size, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // Windows can be slow to find an icon the first time. It is remembered, so the window gets it at once.
        WindowsIcon.For(item.Extension, item.IsFolder);
        if (item.IsCloudOnly)
        {
            return Cloud(item);
        }

        if (!item.IsFolder && item.Size == 0)
        {
            return new IconContent("Filen er tom.");
        }

        try
        {
            return await ReadAsync(item, size, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (CloudOnlyException)
        {
            return Cloud(item);
        }
        catch (PreviewProblemException e)
        {
            return new IconContent(e.Message);
        }
        catch (UnauthorizedAccessException)
        {
            return new IconContent(item.IsFolder ? "Du har ikke adgang til mappen." : "Du har ikke adgang til filen.");
        }
        catch (IOException e)
        {
            return new IconContent(MessageFor(e));
        }
        catch (Exception)
        {
            // A preview is never worth a crash, whatever a codec or a parser comes up with.
            return new IconContent(BrokenMessage);
        }
    }

    private static CloudContent Cloud(PreviewItem item) =>
        new(item.IsFolder ? "Mappen ligger kun i OneDrive" : "Filen ligger kun i OneDrive");

    private static string MessageFor(IOException e)
    {
        const int sharingViolation = 32;
        const int lockViolation = 33;
        const int fileNotFound = 2;
        const int pathNotFound = 3;
        return e switch
        {
            FileNotFoundException or DirectoryNotFoundException => MissingMessage,
            { InnerException: Win32Exception { NativeErrorCode: sharingViolation or lockViolation } } => "Filen er i brug af et andet program.",
            { InnerException: Win32Exception { NativeErrorCode: fileNotFound or pathNotFound } } => MissingMessage,
            _ => BrokenMessage,
        };
    }

    public const string MissingMessage = "Filen findes ikke længere.";

    private async Task<PreviewContent> ReadAsync(PreviewItem item, PreviewSize size, CancellationToken cancellationToken)
    {
        switch (PreviewChoices.For(item))
        {
            case PreviewChoice.Picture:
                return await ReadPictureAsync(item, size, cancellationToken).ConfigureAwait(false);
            case PreviewChoice.Pdf:
                CheckOpens(item);
                var pages = await PdfPages.OpenAsync(drawing, item.Path, cancellationToken).ConfigureAwait(false);
                return new PdfContent(pages) { Facts = [new Fact("Sider", DanishText.Number(pages.Count))] };
            case PreviewChoice.Word:
                return Read(item, stream => ToContent(WordReader.Read(stream, cancellationToken), "Sider"));
            case PreviewChoice.PowerPoint:
                return Read(item, stream => ToContent(PowerPointReader.Read(stream, cancellationToken), "Slides"));
            case PreviewChoice.Excel:
                return Read(item, stream => ToContent(ExcelReader.Read(stream, cancellationToken)));
            case PreviewChoice.Zip:
                return Read(item, stream => ToContent(ZipPackage.Open(stream, MostZipItems, cancellationToken)));
            case PreviewChoice.Media:
                return await ReadMediaAsync(item, cancellationToken).ConfigureAwait(false);
            case PreviewChoice.Folder:
                return new FolderContent(FolderScanner.Read(item.Path, MostFolderItems, LongestFolderScan, cancellationToken));
            case PreviewChoice.Text or PreviewChoice.Unknown or PreviewChoice.Csv or PreviewChoice.Markdown:
                return ReadText(item, cancellationToken);
            default:
                return new IconContent();
        }
    }

    private T Read<T>(PreviewItem item, Func<Stream, T> read)
    {
        using var stream = files.OpenRead(item.Path);
        return read(stream);
    }

    /// <summary>For a file that is read in the other process. Says it when the file is in use, or only in OneDrive.</summary>
    private void CheckOpens(PreviewItem item) => files.OpenRead(item.Path).Dispose();

    public async Task<PictureContent> ReadPictureAsync(PreviewItem item, PreviewSize size, CancellationToken cancellationToken)
    {
        CheckOpens(item);
        var picture = await PictureReader.ReadAsync(drawing, item.Path, size.Width, size.Height, cancellationToken).ConfigureAwait(false);
        List<Fact> facts = [new Fact("Mål", $"{picture.Width} × {picture.Height}")];
        if (picture.Pages > 1)
        {
            facts.Add(new Fact("Sider", DanishText.Number(picture.Pages)));
        }

        return new PictureContent(picture, Glow.Of(picture.Image)) { Facts = facts };
    }

    private PreviewContent ReadText(PreviewItem item, CancellationToken cancellationToken)
    {
        var bytes = Read(item, stream => ReadStart(stream, MostText + 1));
        var isCut = bytes.Length > MostText;
        var text = TextDecoder.Decode(bytes.AsSpan(0, Math.Min(bytes.Length, MostText)));
        cancellationToken.ThrowIfCancellationRequested();
        if (text is null)
        {
            // A file with a text name and other content, or a type nobody has told us about.
            return new IconContent();
        }

        text = ForScreen.Text(text);

        switch (PreviewChoices.For(item))
        {
            case PreviewChoice.Csv:
                var sheet = CsvReader.Read(text, isCut);
                return new TableContent([sheet])
                {
                    Facts = [new Fact("Rækker", (sheet.IsCut ? "over " : "") + DanishText.Number(sheet.Rows.Count)), new Fact("Kolonner", DanishText.Number(sheet.Header.Count))],
                };
            case PreviewChoice.Markdown:
                return new DocumentContent(ForScreen.Blocks(MarkdownReader.Read(text)), isCut);
            default:
                var isCode = item.Kind is FileKind.Code or FileKind.Other || Languages.IsCode(item.Extension) || item.Extension is "log" or "tex" or "bib";
                var lines = CodeLines.From(text, Languages.ForExtension(item.Extension));
                return new TextContent(lines, isCode, isCut)
                {
                    Facts = isCut ? [] : [new Fact("Linjer", DanishText.Number(lines.Count(line => line.Number > 0)))],
                };
        }
    }

    private static byte[] ReadStart(Stream stream, int most)
    {
        var bytes = new byte[Math.Min(most, Math.Max(stream.Length, 0))];
        var length = stream.ReadAtLeast(bytes, bytes.Length, throwOnEndOfStream: false);
        return bytes[..length];
    }

    private async Task<PreviewContent> ReadMediaAsync(PreviewItem item, CancellationToken cancellationToken)
    {
        var isVideo = item.Kind == FileKind.Video;
        if (!MediaReader.IsPlayable(Read(item, stream => ReadStart(stream, 4096))))
        {
            return new MediaContent(item.Path, isVideo, MediaFacts.None, Glow: null, CanPlay: false);
        }

        if (await MediaReader.ReadAsync(drawing, item.Path, isVideo, cancellationToken).ConfigureAwait(false) is not { } media)
        {
            return new MediaContent(item.Path, isVideo, MediaFacts.None, Glow: null, CanPlay: false);
        }

        var facts = new List<Fact>();
        if (media.Duration is { } duration)
        {
            facts.Add(new Fact("Varighed", DanishText.Duration(duration)));
        }

        if (media is { Width: > 0, Height: > 0 })
        {
            facts.Add(new Fact("Mål", $"{media.Width} × {media.Height}"));
        }

        return new MediaContent(item.Path, isVideo, media, Glow.Of(media.Still), CanPlay: true) { Facts = facts };
    }

    private static PreviewContent ToContent(OfficeText document, string pagesLabel)
    {
        if (document.Blocks.Count == 0)
        {
            return new IconContent("Der er ingen tekst i dokumentet.");
        }

        return new DocumentContent(ForScreen.Blocks(document.Blocks), document.IsCut)
        {
            Facts = document.Pages is { } pages ? [new Fact(pagesLabel, DanishText.Number(pages))] : [],
        };
    }

    private static PreviewContent ToContent(Workbook workbook) =>
        workbook.Sheets.Count == 0
            ? new IconContent("Der er ingen ark at vise.")
            : new TableContent(workbook.Sheets) { Facts = [new Fact("Ark", DanishText.Number(workbook.TotalSheets))] };

    private static PreviewContent ToContent(ZipPackage zip)
    {
        if (zip.Items.Count == 0)
        {
            return new IconContent("Zip-filen er tom.");
        }

        var isCut = zip.TotalItems > zip.Items.Count;
        foreach (var extension in zip.Items.Select(item => ArchiveRow.ExtensionOf(item.Name)).Distinct().Take(50))
        {
            WindowsIcon.For(extension, isFolder: false);
        }

        var listed = zip.Items.Where(item => !item.IsFolder).ToList();
        var facts = new List<Fact> { new("Indhold", isCut ? "over " + DanishText.Number(zip.Items.Count) + " filer" : DanishText.Count(listed.Count, "fil", "filer")) };
        if (!isCut)
        {
            facts.Add(new Fact("Pakket ud", DanishText.Size(listed.Sum(item => Math.Max(0, item.Size)))));
        }

        return new ArchiveContent(zip.Items, isCut) { Facts = facts };
    }
}
