using System.Diagnostics;
using Windows.Data.Pdf;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;
using Windows.System.UserProfile;

namespace Stifinder.Core.Indexing;

/// <summary>Reads text in pictures and scanned PDFs with the recognition built into Windows. Nothing leaves the computer.</summary>
internal static class PictureText
{
    // Icons and buttons. Nobody searches for the word on a button.
    private const uint SmallestWidth = 200;
    private const uint SmallestHeight = 80;

    private const uint LongestSide = 3200; // larger pictures take longer without being read better
    private const uint SmallText = 1000; // screenshots this small are read better when they are enlarged
    private const double PixelsPerPoint = 2.2; // about 200 dots per inch

    private static readonly Lazy<string?> Language = new(FindLanguage);

    /// <summary>False when Windows has no language for text recognition installed.</summary>
    public static bool IsAvailable => Language.Value is not null;

    public static MaskedText ReadPicture(string path, ReadLimits limits, CancellationToken cancellationToken)
    {
        using var file = SafeOpen.Read(path);
        return Wait(ReadPictureAsync(file, limits, cancellationToken));
    }

    public static MaskedText ReadPdf(string path, ReadLimits limits, CancellationToken cancellationToken)
    {
        using var file = SafeOpen.Read(path);
        return Wait(ReadPdfAsync(file, limits, cancellationToken));
    }

    internal static string? PickLanguage(IReadOnlyList<string> wanted, IReadOnlyList<string> installed)
    {
        // The user's own languages first, and among those Danish, because it has all the English letters and æ, ø and å.
        var own = wanted.Select(Find).OfType<string>().ToList();
        return own.Find(IsDanish) ?? own.FirstOrDefault() ?? Find("da") ?? Find("en") ?? (installed.Count > 0 ? installed[0] : null);

        string? Find(string language) =>
            installed.FirstOrDefault(tag => tag.Equals(language, StringComparison.OrdinalIgnoreCase)) ??
            installed.FirstOrDefault(tag => Primary(tag).Equals(Primary(language), StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsDanish(string tag) => Primary(tag).Equals("da", StringComparison.OrdinalIgnoreCase);

    private static string Primary(string tag) => tag.Split('-')[0];

    private static string? FindLanguage()
    {
        try
        {
            return PickLanguage([.. GlobalizationPreferences.Languages], [.. OcrEngine.AvailableRecognizerLanguages.Select(language => language.LanguageTag)]);
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or TypeLoadException or InvalidOperationException)
        {
            return null; // editions of Windows without the media parts
        }
    }

    private static OcrEngine Engine() =>
        (Language.Value is { } tag ? OcrEngine.TryCreateFromLanguage(new global::Windows.Globalization.Language(tag)) : null)
        ?? throw new NotSupportedException("No language for text recognition.");

    /// <summary>The reading runs on a thread of its own that has nothing else to do.</summary>
    private static MaskedText Wait(Task<MaskedText> task) => task.GetAwaiter().GetResult();

    private static async Task<MaskedText> ReadPictureAsync(Stream file, ReadLimits limits, CancellationToken cancellationToken)
    {
        using var source = file.AsRandomAccessStream();
        var decoder = await BitmapDecoder.CreateAsync(source).AsTask(cancellationToken).ConfigureAwait(false);
        var text = new TextBuffer(limits.MaxCharacters, cancellationToken);
        if (decoder.OrientedPixelWidth >= SmallestWidth && decoder.OrientedPixelHeight >= SmallestHeight)
        {
            await RecognizeAsync(decoder, text, cancellationToken).ConfigureAwait(false);
        }

        return text.ToMasked();
    }

    private static async Task<MaskedText> ReadPdfAsync(Stream file, ReadLimits limits, CancellationToken cancellationToken)
    {
        using var source = file.AsRandomAccessStream();
        var document = await PdfDocument.LoadFromStreamAsync(source).AsTask(cancellationToken).ConfigureAwait(false);
        var text = new TextBuffer(limits.MaxCharacters, cancellationToken);
        var pages = Math.Min(document.PageCount, (uint)limits.MaxScannedPages);
        var clock = Stopwatch.StartNew();
        for (uint number = 0; number < pages && !text.IsFull && clock.Elapsed < limits.EnoughTime * 3; number++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var page = document.GetPage(number);
            using var picture = new InMemoryRandomAccessStream();
            var options = new PdfPageRenderOptions();
            var scale = Math.Min(PixelsPerPoint, LongestSide / Math.Max(1, Math.Max(page.Size.Width, page.Size.Height)));
            options.DestinationWidth = (uint)Math.Max(1, page.Size.Width * scale);
            options.DestinationHeight = (uint)Math.Max(1, page.Size.Height * scale);
            await page.RenderToStreamAsync(picture, options).AsTask(cancellationToken).ConfigureAwait(false);
            var decoder = await BitmapDecoder.CreateAsync(picture).AsTask(cancellationToken).ConfigureAwait(false);
            await RecognizeAsync(decoder, text, cancellationToken).ConfigureAwait(false);
        }

        return text.ToMasked();
    }

    private static async Task RecognizeAsync(BitmapDecoder decoder, TextBuffer into, CancellationToken cancellationToken)
    {
        var longest = Math.Max(decoder.PixelWidth, decoder.PixelHeight);
        var limit = Math.Min(LongestSide, OcrEngine.MaxImageDimension);
        var scale = longest > limit ? (double)limit / longest : longest < SmallText ? 2 : 1;
        var transform = new BitmapTransform
        {
            ScaledWidth = (uint)Math.Max(1, decoder.PixelWidth * scale),
            ScaledHeight = (uint)Math.Max(1, decoder.PixelHeight * scale),
            InterpolationMode = BitmapInterpolationMode.Fant,
        };
        using var bitmap = await decoder.GetSoftwareBitmapAsync(
            BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, transform, ExifOrientationMode.RespectExifOrientation, ColorManagementMode.DoNotColorManage)
            .AsTask(cancellationToken).ConfigureAwait(false);
        var result = await Engine().RecognizeAsync(bitmap).AsTask(cancellationToken).ConfigureAwait(false);
        foreach (var line in result.Lines)
        {
            into.Append(line.Text);
            into.Append('\n');
        }
    }
}
