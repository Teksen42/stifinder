using Stifinder.Core.Indexing;

namespace Stifinder.Core.Tests.Indexing;

public sealed class PictureTextTests : IDisposable
{
    private readonly TempFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Reads_text_in_a_picture()
    {
        RequireRecognition();
        var path = _folder.WriteBytes("brev.png", await TestFiles.PngAsync("Kvittering fra Elgiganten\nGaranti i to aar\nNummer 010203-1234"));

        var text = PictureText.ReadPicture(path, new ReadLimits(), Token).Value;

        Assert.Contains("Elgiganten", text, StringComparison.Ordinal);
        Assert.Contains("Garanti", text, StringComparison.Ordinal);
        Assert.Contains("[CPR]", text, StringComparison.Ordinal);
        Assert.DoesNotContain("1234", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Reads_a_scanned_pdf()
    {
        RequireRecognition();
        var path = _folder.WriteBytes("scan.pdf", TestFiles.ScannedPdf(
            await TestFiles.PngAsync("Lejekontrakt for lejligheden"), await TestFiles.PngAsync("Depositum og husleje")));
        Assert.True(FileText.Read(path, FileReader.Pdf, new ReadLimits(), Token).LooksScanned);

        var text = PictureText.ReadPdf(path, new ReadLimits(), Token).Value;

        Assert.Contains("Lejekontrakt", text, StringComparison.Ordinal);
        Assert.Contains("Depositum", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Reads_only_the_first_pages_of_a_scanned_pdf()
    {
        RequireRecognition();
        var path = _folder.WriteBytes("scan.pdf", TestFiles.ScannedPdf(await TestFiles.PngAsync("Forside"), await TestFiles.PngAsync("Bagside")));

        var text = PictureText.ReadPdf(path, new ReadLimits { MaxScannedPages = 1 }, Token).Value;

        Assert.Contains("Forside", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Bagside", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(64, 64)]
    [InlineData(1000, 40)]
    [InlineData(150, 900)]
    public async Task Skips_tiny_pictures(int width, int height)
    {
        var path = _folder.WriteBytes("ikon.png", await TestFiles.EmptyPngAsync(width, height));

        Assert.False(PictureText.ReadPicture(path, new ReadLimits(), Token).HasContent);
    }

    [Fact]
    public async Task A_picture_without_text_is_fine()
    {
        var path = _folder.WriteBytes("sort.png", await TestFiles.EmptyPngAsync(800, 600));

        Assert.False(PictureText.ReadPicture(path, new ReadLimits(), Token).HasContent);
    }

    [Fact]
    public void A_broken_picture_throws()
    {
        var path = _folder.Write("brudt.png", "ikke et billede");

        Assert.ThrowsAny<Exception>(() => PictureText.ReadPicture(path, new ReadLimits(), Token));
        Assert.ThrowsAny<Exception>(() => PictureText.ReadPdf(path, new ReadLimits(), Token));
    }

    [Fact]
    public async Task Never_opens_a_picture_that_is_only_in_the_cloud()
    {
        var path = _folder.WriteBytes("sky.png", await TestFiles.EmptyPngAsync(800, 600));
        File.SetAttributes(path, FileAttributes.Offline);

        Assert.Throws<CloudOnlyException>(() => PictureText.ReadPicture(path, new ReadLimits(), Token));
        Assert.Throws<CloudOnlyException>(() => PictureText.ReadPdf(path, new ReadLimits(), Token));
    }

    [Theory]
    [InlineData("en-US da-DK", "en-US da", "da")] // Danish has all the English letters, but not the other way round
    [InlineData("en-US", "en-US da", "en-US")]
    [InlineData("tr-TR de-DE", "de-DE en-US", "de-DE")]
    [InlineData("tr-TR", "en-US da", "da")]
    [InlineData("tr-TR", "fr-FR en-GB", "en-GB")]
    [InlineData("tr-TR", "fr-FR", "fr-FR")]
    [InlineData("da-DK", "", null)]
    public void Picks_a_language_that_is_there(string wanted, string installed, string? expected) =>
        Assert.Equal(expected, PictureText.PickLanguage(Split(wanted), Split(installed)));

    private static string[] Split(string text) => text.Split(' ', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>The build server may have no language for text recognition. The program has to work without, but then this cannot be tested.</summary>
    private static void RequireRecognition() => Assert.SkipUnless(PictureText.IsAvailable, "Windows har intet sprog til tekstgenkendelse her.");
}
