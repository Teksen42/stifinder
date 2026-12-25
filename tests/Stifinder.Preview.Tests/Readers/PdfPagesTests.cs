using System.Diagnostics;
using Stifinder.Core.Drawing;
using Stifinder.Preview.Readers;
using Stifinder.Preview.Tests.Drawing;

namespace Stifinder.Preview.Tests.Readers;

/// <summary>PDF pages, drawn by Windows in a process of its own, which here is this test program started once more.</summary>
public sealed class PdfPagesTests : IDisposable
{
    private readonly TempFolder _folder = new();
    private readonly List<DrawingHost> _hosts = [];

    public void Dispose()
    {
        _hosts.ForEach(host => host.Dispose());
        _folder.Dispose();
    }

    private static CancellationToken None => TestContext.Current.CancellationToken;

    private DrawingHost Host(DrawingLimits? limits = null)
    {
        var host = Drawings.Host(limits);
        _hosts.Add(host);
        return host;
    }

    [Theory]
    [InlineData(64L * 1024 * 1024)]
    [InlineData(0L)] // a large file is opened again for each page
    public async Task Pages_are_drawn_at_the_width_asked_for(long keepInMemory)
    {
        var path = SampleFiles.Pdf(_folder.Combine("a.pdf"), "Side et", "Side to", "Side tre");
        var pages = await PdfPages.OpenAsync(Host(DrawingLimits.Usual with { KeepInMemory = keepInMemory }), path, None);

        Assert.Equal(3, pages.Count);
        Assert.Equal(842.0 / 595.0, pages.HeightPerWidth(1), 2);
        var picture = await pages.DrawAsync(1, 500, None);
        Assert.NotNull(picture);
        Assert.Equal((500, 708), (picture.PixelWidth, picture.PixelHeight));
        Assert.True(picture.IsFrozen);
        Assert.Equal(255, SampleFiles.PixelAt(picture, 0.02, 0.02).G);
        var line = SampleFiles.PixelAt(picture, 0.3, 1 - (704.0 / 842)); // the blue line under the heading
        Assert.InRange(line.B - line.R, 100, 255);

        // Nobody holds the file while its pages are on screen.
        using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
        }
    }

    [Fact]
    public async Task A_broken_pdf_is_a_problem_to_tell()
    {
        var host = Host();
        await Assert.ThrowsAsync<PreviewProblemException>(() => PdfPages.OpenAsync(host, _folder.Write("a.pdf", "%PDF-1.4 nej"), None));
        await Assert.ThrowsAsync<PreviewProblemException>(() => PdfPages.OpenAsync(host, _folder.Write("b.pdf", new string('\0', 100)), None));
        Assert.Equal(1, host.Starts); // a broken file is no reason for a new process
    }

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(6)]
    [InlineData(0)]
    public async Task A_pdf_with_a_password_says_that_it_has_one(int version)
    {
        var problem = await Assert.ThrowsAsync<PreviewProblemException>(() => PdfPages.OpenAsync(Host(), HostilePdf.WithPassword(_folder.Combine("a.pdf"), version), None));
        Assert.Equal("Filen er beskyttet med adgangskode. Åbn filen for at se den.", problem.Message);
    }

    /// <summary>
    /// Found in the security review on 25 December 2026. Windows' own PDF reader does not finish drawing the page, does
    /// not stop when it is told to, and goes on using a processor. So the process it runs in is stopped.
    /// </summary>
    [Fact]
    public async Task A_pdf_that_windows_never_finishes_drawing_can_be_given_up_on()
    {
        var host = Host(DrawingLimits.Usual with { Longest = TimeSpan.FromSeconds(5) });
        var pages = await PdfPages.OpenAsync(host, HostilePdf.Endless(_folder.Combine("uendelig.pdf")), None);
        var stuck = host.ProcessId!.Value;
        var clock = Stopwatch.StartNew();

        Assert.Null(await pages.DrawAsync(0, 800, None));
        Assert.InRange(clock.Elapsed, TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(30));
        await Drawings.WaitUntilGoneAsync(stuck);

        // The page is not tried again every time it is scrolled past.
        Assert.Null(await pages.DrawAsync(0, 700, None));
        Assert.Equal((1, null), (host.Starts, host.ProcessId));

        // And the next file is drawn as if nothing had happened.
        var next = await PdfPages.OpenAsync(host, SampleFiles.Pdf(_folder.Combine("god.pdf"), "Side et"), None);
        Assert.NotNull(await next.DrawAsync(0, 300, None));
        Assert.Equal(2, host.Starts);
    }

    [Fact]
    public async Task Another_file_does_not_wait_for_a_page_nobody_wants_any_more()
    {
        var host = Host(DrawingLimits.Usual with { Longest = TimeSpan.FromMinutes(5), AfterCancel = TimeSpan.FromSeconds(4) });
        var pages = await PdfPages.OpenAsync(host, HostilePdf.Endless(_folder.Combine("uendelig.pdf")), None);
        using var scrolledAway = CancellationTokenSource.CreateLinkedTokenSource(None);
        var drawing = pages.DrawAsync(0, 800, scrolledAway.Token);
        await Task.Delay(300, None);
        var clock = Stopwatch.StartNew();
        await scrolledAway.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => drawing);
        Assert.NotNull(host.ProcessId); // the one who asked is let go at once, and not when the process has been stopped

        var next = await PdfPages.OpenAsync(host, SampleFiles.Pdf(_folder.Combine("god.pdf"), "Side et"), None);
        Assert.NotNull(await next.DrawAsync(0, 300, None));
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(60), $"{clock.Elapsed}");
    }

    [Fact]
    public async Task A_process_that_dies_between_pages_is_replaced()
    {
        var host = Host();
        var pages = await PdfPages.OpenAsync(host, SampleFiles.Pdf(_folder.Combine("a.pdf"), "Side et", "Side to"), None);
        Assert.NotNull(await pages.DrawAsync(0, 300, None));

        Drawings.Kill(host.ProcessId!.Value);

        Assert.NotNull(await pages.DrawAsync(1, 300, None));
        Assert.Equal(2, host.Starts);
    }

    [Fact]
    public async Task A_process_that_dies_in_the_middle_of_a_page_costs_no_more_than_the_page()
    {
        var host = Host(DrawingLimits.Usual with { Longest = TimeSpan.FromMinutes(5) });
        var pages = await PdfPages.OpenAsync(host, HostilePdf.Endless(_folder.Combine("uendelig.pdf")), None);
        var drawing = pages.DrawAsync(0, 800, None);
        for (var death = 1; death <= 2; death++)
        {
            // Asked once more, in a new process, before the page is written off.
            var clock = Stopwatch.StartNew();
            while ((host.Starts < death || host.ProcessId is null) && clock.Elapsed < TimeSpan.FromSeconds(30))
            {
                await Task.Delay(25, None);
            }

            await Task.Delay(500, None);
            Drawings.Kill(host.ProcessId!.Value);
        }

        Assert.Null(await drawing.WaitAsync(TimeSpan.FromSeconds(30), None));
        var next = await PdfPages.OpenAsync(host, SampleFiles.Pdf(_folder.Combine("god.pdf"), "Side et"), None);
        Assert.NotNull(await next.DrawAsync(0, 300, None));
    }

    [Theory]
    [InlineData("0 0 14400 14400")]
    [InlineData("0 0 1 100000")]
    [InlineData("0 0 100000 1")]
    [InlineData("0 0 200000000 200000000")]
    [InlineData("0 0 0.0001 0.0001")]
    [InlineData("0 0 0 0")]
    [InlineData("0 0 -600 -800")]
    [InlineData("0 0 99999999999999999999999999999999999999999999 1")]
    [InlineData("nej 0 600 800")]
    public async Task A_page_of_absurd_size_is_kept_within_limits(string box)
    {
        var host = Host();
        PdfPages pages;
        try
        {
            pages = await PdfPages.OpenAsync(host, HostilePdf.OfSize(_folder.Combine("a.pdf"), box), None);
        }
        catch (PreviewProblemException)
        {
            return; // Windows would not have it at all
        }

        Assert.InRange(pages.HeightPerWidth(0), 0.05, 20);
        if (await pages.DrawAsync(0, 1800, None) is { } picture)
        {
            Assert.InRange(picture.PixelWidth, 1, 1800);
            Assert.InRange((long)picture.PixelWidth * picture.PixelHeight, 1, DrawingLimits.MostPixels);
        }

        Assert.Equal(1, host.Starts); // held to the limit, and not stopped by it
    }

    [Fact]
    public async Task Quick_changes_between_files_end_with_the_right_one_and_one_process()
    {
        // With more patience than usual, or a busy computer decides how many processes there are.
        var host = Host(DrawingLimits.Usual with { AfterCancel = TimeSpan.FromSeconds(8) });
        string[] paths =
        [
            SampleFiles.Pdf(_folder.Combine("en.pdf"), "a"),
            SampleFiles.Pdf(_folder.Combine("to.pdf"), "a", "b"),
            SampleFiles.Pdf(_folder.Combine("tre.pdf"), "a", "b", "c"),
        ];
        var random = new Random(4);
        for (var i = 0; i < 80; i++)
        {
            using var chosen = CancellationTokenSource.CreateLinkedTokenSource(None);
            chosen.CancelAfter(random.Next(0, 40));
            try
            {
                var which = random.Next(paths.Length);
                var pages = await PdfPages.OpenAsync(host, paths[which], chosen.Token);
                Assert.Equal(which + 1, pages.Count);
                await pages.DrawAsync(which, 200, chosen.Token);
            }
            catch (OperationCanceledException)
            {
            }
        }

        var last = await PdfPages.OpenAsync(host, paths[2], None);
        Assert.Equal(3, last.Count);
        Assert.NotNull(await last.DrawAsync(2, 300, None));
        Assert.Equal(1, host.Starts);
    }

    [Fact]
    public async Task A_file_that_is_gone_gives_no_picture()
    {
        var path = SampleFiles.Pdf(_folder.Combine("a.pdf"), "Side et");
        var pages = await PdfPages.OpenAsync(Host(DrawingLimits.Usual with { KeepInMemory = 0 }), path, None);
        File.Delete(path);
        Assert.Null(await pages.DrawAsync(0, 300, None));
    }

    [Fact]
    public async Task Without_a_program_to_draw_in_nothing_is_drawn_in_the_window_instead()
    {
        using var host = new DrawingHost(Path.Combine(_folder.Path, "findes-ikke.exe"), DrawingLimits.Usual);
        var path = SampleFiles.Pdf(_folder.Combine("a.pdf"), "Side et");
        await Assert.ThrowsAsync<PreviewProblemException>(() => PdfPages.OpenAsync(host, path, None));
    }
}
