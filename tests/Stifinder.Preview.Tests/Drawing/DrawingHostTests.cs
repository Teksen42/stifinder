using System.Buffers.Binary;
using Stifinder.Core.Drawing;

namespace Stifinder.Preview.Tests.Drawing;

public sealed class DrawingHostTests : IDisposable
{
    private readonly TempFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    private static CancellationToken None => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_process_is_closed_when_nothing_is_shown_for_a_while_and_not_before()
    {
        using var host = Drawings.Host(DrawingLimits.Usual with { Idle = TimeSpan.FromMilliseconds(300) });
        var path = SampleFiles.Pdf(_folder.Combine("a.pdf"), "Side et");
        host.IsShowing = true;
        await host.OpenPdfAsync(path, None);
        var process = host.ProcessId!.Value;
        await Task.Delay(1200, None);
        Assert.True(Drawings.IsRunning(process)); // somebody is reading a page, and will soon want the next

        host.IsShowing = false;
        await Drawings.WaitUntilGoneAsync(process);
        Assert.Null(host.ProcessId);

        await host.OpenPdfAsync(path, None);
        Assert.Equal(2, host.Starts);
    }

    [Fact]
    public async Task Closing_stops_a_process_that_is_busy_and_starts_no_other()
    {
        using var host = Drawings.Host();
        var path = HostilePdf.Endless(_folder.Combine("uendelig.pdf"));
        await host.OpenPdfAsync(path, None);
        var process = host.ProcessId!.Value;
        var drawing = host.DrawPageAsync(path, 0, 600, (_, _, _) => true, None);
        await Task.Delay(300, None);

        host.Close();

        await Drawings.WaitUntilGoneAsync(process);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => drawing);
        await Task.Delay(300, None);
        Assert.Equal((1, null), (host.Starts, host.ProcessId));
    }

    /// <summary>
    /// The process is waited for on a thread, for up to ten seconds. Taken from the ones everybody shares, a few drawings at
    /// once on a small computer left none for the alarm that stops them.
    /// </summary>
    [Fact]
    public async Task Waiting_for_the_process_does_not_take_a_thread_from_the_others()
    {
        using var host = Drawings.Host();
        var path = SampleFiles.Pdf(_folder.Combine("a.pdf"), "en");
        await host.OpenPdfAsync(path, None);
        Assert.False(await host.DrawPageAsync(path, 0, 300, (_, _, _) => Thread.CurrentThread.IsThreadPoolThread, None));
    }

    /// <summary>The alarm may be late. A process that ran out of memory in the meantime still had its time.</summary>
    [Theory]
    [InlineData(true, 10, false, DrawingProblem.TookTooLong)]
    [InlineData(false, 11, false, DrawingProblem.TookTooLong)]
    [InlineData(false, 11, true, DrawingProblem.TookTooLong)]
    [InlineData(false, 3, true, DrawingProblem.Broken)]
    [InlineData(false, 3, false, null)]
    public void A_process_that_stops_after_its_time_took_too_long(bool alarmed, int seconds, bool isLast, DrawingProblem? expected) =>
        Assert.Equal(expected, DrawingHost.WhyItStopped(alarmed, TimeSpan.FromSeconds(seconds), TimeSpan.FromSeconds(10), isLast));

    [Fact]
    public async Task A_path_means_the_same_file_in_the_process_as_here()
    {
        using var host = Drawings.Host();
        var path = Path.GetRelativePath(Environment.CurrentDirectory, SampleFiles.Pdf(_folder.Combine("a.pdf"), "en", "to"));
        Assert.SkipWhen(Path.IsPathRooted(path), "The temporary files are on another drive.");
        Assert.Equal(2, (await host.OpenPdfAsync(path, None)).Pages);
    }

    [Theory]
    [InlineData(100_000, 100_000, 0)] // more than the program will set aside
    [InlineData(100_000, 100_000, 4)]
    [InlineData(int.MaxValue, int.MaxValue, 4)] // the product does not fit in a number
    [InlineData(10, 10, 399)]
    [InlineData(10, 10, int.MaxValue)]
    [InlineData(0, 10, 0)]
    [InlineData(-10, -10, 400)]
    [InlineData(301, 10, 301 * 40)] // wider than what was asked for
    public void An_answer_that_is_larger_than_what_was_asked_for_is_not_believed(int width, int height, int length)
    {
        using var good = new MemoryStream();
        DrawingProtocol.Write(good, new DrawingReply(DrawingStatus.Done) { Picture = new DrawnPixels(10, 10, false, new byte[400]) });
        var bytes = good.ToArray();
        var at = bytes.Length - 400 - 12;
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(at), width);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(at + 4), height);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(at + 8), length);
        var request = new DrawingRequest(DrawingKind.PdfPage, @"C:\a.pdf") { Width = 300, Height = 1000 };

        Assert.Throws<InvalidDataException>(() => DrawingProtocol.ReadReply(new MemoryStream(bytes), request));
    }

    [Fact]
    public void A_request_and_an_answer_arrive_as_they_were_sent()
    {
        using var stream = new MemoryStream();
        var request = new DrawingRequest(DrawingKind.PdfPage, "C:\\halv \ud83d smiley.pdf") { Page = 7, Width = 300, Height = 400, KeepInMemory = 5_000_000_000 };
        DrawingProtocol.Write(stream, request);
        stream.Position = 0;
        var first = stream.ReadByte();
        Assert.True(DrawingProtocol.IsRequest(first));
        Assert.Equal(request, DrawingProtocol.ReadRequest(first, stream));

        using var answer = new MemoryStream();
        DrawingProtocol.Write(answer, new DrawingReply(DrawingStatus.Done) { Numbers = [3, 1.5], Texts = ["Titel"], Picture = new DrawnPixels(1, 2, true, [1, 2, 3, 4, 5, 6, 7, 8]) });
        answer.Position = 0;
        var reply = DrawingProtocol.ReadReply(answer, request);
        Assert.Equal([3, 1.5], reply.Numbers);
        Assert.Equal(["Titel"], reply.Texts);
        Assert.Equal((1, 2, true), (reply.Picture!.Width, reply.Picture.Height, reply.Picture.IsTransparent));
        Assert.Equal([1, 2, 3, 4, 5, 6, 7, 8], reply.Picture.Pixels.AsSpan(0, 8).ToArray());
    }

    /// <summary>
    /// The window makes a place for every page, so a number of pages is memory in the window itself. Windows cannot count
    /// more than a million or two in the time a file gets, so a larger number does not come from a file.
    /// </summary>
    [Theory]
    [InlineData(int.MaxValue)]
    [InlineData(DrawingHost.MostPages + 1)]
    [InlineData(0)]
    [InlineData(-3)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void A_number_of_pages_no_file_can_have_is_not_believed(double pages)
    {
        var reply = new DrawingReply(DrawingStatus.Done) { Numbers = [pages, 1.414] };

        Assert.Equal(DrawingProblem.Broken, Assert.Throws<DrawingException>(() => DrawingHost.Outline(reply)).Problem);
    }

    [Fact]
    public void A_long_document_keeps_its_pages()
    {
        var outline = DrawingHost.Outline(new DrawingReply(DrawingStatus.Done) { Numbers = [DrawingHost.MostPages, 1.414, double.NaN] });

        Assert.Equal(DrawingHost.MostPages, outline.Pages);
        Assert.Equal([1.414, 1.414], outline.HeightPerWidth);
    }

    [Fact]
    public void Noise_is_not_an_answer()
    {
        var random = new Random(1);
        var request = new DrawingRequest(DrawingKind.PdfOpen, @"C:\a.pdf") { Width = 300, Height = 400 };
        for (var i = 0; i < 2000; i++)
        {
            var bytes = new byte[random.Next(200)];
            random.NextBytes(bytes);
            bytes.AsSpan(0, Math.Min(bytes.Length, random.Next(20))).Clear();
            try
            {
                DrawingProtocol.ReadReply(new MemoryStream(bytes), request);
            }
            catch (Exception e) when (e is InvalidDataException or EndOfStreamException)
            {
            }
        }
    }
}
