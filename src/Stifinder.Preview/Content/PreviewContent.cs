using System.Windows.Media.Imaging;
using Stifinder.Preview.Readers;

namespace Stifinder.Preview.Content;

/// <summary>One line in the block of facts, such as "Mål" and "1920 × 1080".</summary>
internal sealed record Fact(string Label, string Value);

/// <summary>The room for the preview in real pixels on screen.</summary>
internal sealed record PreviewSize(int Width, int Height);

/// <summary>What is shown for a file. Made off the UI thread, and never changed afterwards.</summary>
internal abstract record PreviewContent
{
    /// <summary>What only the content could tell. The facts Windows knows come before these.</summary>
    public IReadOnlyList<Fact> Facts { get; init; } = [];
}

/// <param name="Glow">The colours of the picture, for the light behind it.</param>
internal sealed record PictureContent(Picture Picture, BitmapSource? Glow) : PreviewContent;

internal sealed record PdfContent(PdfPages Pages) : PreviewContent;

internal sealed record TextContent(IReadOnlyList<CodeLine> Lines, bool IsCode, bool IsCut) : PreviewContent;

internal sealed record DocumentContent(IReadOnlyList<DocBlock> Blocks, bool IsCut) : PreviewContent;

internal sealed record TableContent(IReadOnlyList<TableSheet> Sheets) : PreviewContent;

/// <param name="CanPlay">False for a file that is not really sound or video.</param>
internal sealed record MediaContent(string Path, bool IsVideo, MediaFacts Media, BitmapSource? Glow, bool CanPlay) : PreviewContent;

internal sealed record ArchiveContent(IReadOnlyList<ZipItem> Items, bool IsCut) : PreviewContent;

internal sealed record FolderContent(FolderSummary Summary) : PreviewContent;

/// <summary>The large icon, and a message when there is something to say.</summary>
internal sealed record IconContent(string? Message = null) : PreviewContent;

/// <summary>The file is not on this computer, and is not fetched to show it.</summary>
internal sealed record CloudContent(string Message) : PreviewContent;
