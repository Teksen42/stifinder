using Stifinder.Preview.Readers;

namespace Stifinder.Preview.Tests.Readers;

public sealed class PdfPagesTests : IDisposable
{
    private readonly TempFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    private static CancellationToken None => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(PdfPages.KeepInMemory)]
    [InlineData(0L)] // a large file is opened again for each page
    public async Task Pages_are_drawn_at_the_width_asked_for(long keepInMemory)
    {
        var path = SampleFiles.Pdf(_folder.Combine("a.pdf"), "Side et", "Side to", "Side tre");
        var pages = await PdfPages.OpenAsync(() => new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete), keepInMemory, None);

        Assert.Equal(3, pages.Count);
        Assert.Equal(842.0 / 595.0, pages.HeightPerWidth(1), 2);
        var picture = await pages.DrawAsync(1, 500, None);
        Assert.NotNull(picture);
        Assert.Equal(500, picture.PixelWidth);
        Assert.True(picture.IsFrozen);
        Assert.Equal(255, SampleFiles.PixelAt(picture, 0.02, 0.02).G);

        // Nobody holds the file while its pages are on screen.
        using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
        }
    }

    [Fact]
    public async Task A_broken_pdf_is_a_problem_to_tell()
    {
        await Assert.ThrowsAsync<PreviewProblemException>(() => PdfPages.OpenAsync(() => new MemoryStream("%PDF-1.4 nej"u8.ToArray()), PdfPages.KeepInMemory, None));
        await Assert.ThrowsAsync<PreviewProblemException>(() => PdfPages.OpenAsync(() => new MemoryStream(new byte[100]), PdfPages.KeepInMemory, None));
    }

    [Fact]
    public async Task A_file_that_is_gone_gives_no_picture()
    {
        var path = SampleFiles.Pdf(_folder.Combine("a.pdf"), "Side et");
        var pages = await PdfPages.OpenAsync(() => File.OpenRead(path), 0, None);
        File.Delete(path);
        Assert.Null(await pages.DrawAsync(0, 300, None));
    }
}
