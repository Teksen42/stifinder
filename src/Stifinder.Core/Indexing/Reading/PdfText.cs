using System.Diagnostics;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace Stifinder.Core.Indexing;

internal static class PdfText
{
    /// <summary>Fewer letters than this on an average page, and the PDF is most likely pictures of paper.</summary>
    private const int LettersOnAPage = 40;

    private static readonly ContentOrderTextExtractor.Options Layout = new()
    {
        ReplaceWhitespaceWithSpace = true,
        SeparateParagraphsWithDoubleNewline = true,
        NegativeGapAsWhitespace = true, // the next column can be drawn first, and must not be glued on
    };

    /// <returns>True when the pages look scanned.</returns>
    public static bool Read(Stream stream, ReadLimits limits, TextBuffer into, CancellationToken cancellationToken)
    {
        var clock = Stopwatch.StartNew();
        using var document = PdfDocument.Open(stream, new ParsingOptions { UseLenientParsing = true, SkipMissingFonts = true, ClipPaths = false });
        var pages = Math.Min(document.NumberOfPages, limits.MaxPdfPages);
        var letters = 0;
        var failed = 0;
        Exception? last = null;
        var read = 0;
        for (var number = 1; number <= pages && !into.IsFull && clock.Elapsed < limits.EnoughTime; number++, read++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var text = ContentOrderTextExtractor.GetText(document.GetPage(number), Layout);
                letters += text.Count(char.IsLetter);
                into.Append(text);
                into.Append('\n');
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                // One bad page. The rest can be fine.
                failed++;
                last = e;
            }
        }

        if (failed > 0 && failed == read)
        {
            throw new InvalidDataException("No page could be read.", last);
        }

        return !into.IsFull && letters < LettersOnAPage * (long)read;
    }
}
