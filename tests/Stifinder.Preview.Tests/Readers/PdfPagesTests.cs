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

    /// <summary>
    /// An open fault, found in the security review on 25 December 2026, and the reason the test only runs when asked for
    /// (<c>-explicit only</c>): it fails. Two forms that draw each other, 700 bytes in all. Windows' own PDF reader does
    /// not finish drawing the page, does not stop when it is told to, and goes on using a processor until the program is
    /// closed. The index has its files read in a process that can be stopped (ReadingWorker in Stifinder.Core). The
    /// preview draws in the program itself, and should have the page drawn the same way before it is put in the window.
    /// </summary>
    [Fact(Explicit = true)]
    public async Task A_pdf_that_windows_never_finishes_drawing_can_be_given_up_on()
    {
        const string form = "<< /Type /XObject /Subtype /Form /BBox [0 0 10 10] /Resources << /XObject << /F 5 0 R /G 6 0 R >> >> /Length 11 >>\nstream\n";
        string[] objects =
        [
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 600 800] /Contents 4 0 R /Resources << /XObject << /F 5 0 R >> >> >>",
            "<<  /Length 5 >>\nstream\n/F Do\nendstream",
            form + "/G Do /G Do\nendstream",
            form + "/F Do /F Do\nendstream",
        ];
        var pdf = new System.Text.StringBuilder("%PDF-1.4\n");
        var offsets = new List<int>();
        for (var i = 0; i < objects.Length; i++)
        {
            offsets.Add(pdf.Length);
            pdf.Append(System.Globalization.CultureInfo.InvariantCulture, $"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }

        var table = pdf.Length;
        pdf.Append(System.Globalization.CultureInfo.InvariantCulture, $"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
        offsets.ForEach(offset => pdf.Append(System.Globalization.CultureInfo.InvariantCulture, $"{offset:D10} 00000 n \n"));
        pdf.Append(System.Globalization.CultureInfo.InvariantCulture, $"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{table}\n%%EOF\n");
        var bytes = System.Text.Encoding.ASCII.GetBytes(pdf.ToString());
        using var patience = CancellationTokenSource.CreateLinkedTokenSource(None);
        patience.CancelAfter(TimeSpan.FromSeconds(3));

        var drawing = Task.Run(
            async () =>
            {
                var pages = await PdfPages.OpenAsync(() => new MemoryStream(bytes), PdfPages.KeepInMemory, patience.Token);
                return await pages.DrawAsync(0, 800, patience.Token);
            },
            None);
        var first = await Task.WhenAny(drawing, Task.Delay(TimeSpan.FromSeconds(20), None));

        Assert.Same(drawing, first); // given up on after three seconds, and still not back after twenty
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
