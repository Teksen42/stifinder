using System.Diagnostics;
using Stifinder.Core.Drawing;
using Stifinder.Preview.Readers;
using Stifinder.Preview.Tests.Drawing;

namespace Stifinder.Preview.Tests.Readers;

public sealed class PictureReaderTests : IDisposable
{
    private readonly TempFolder _folder = new();

    private readonly DrawingHost _drawing = Drawings.Host();

    public void Dispose()
    {
        _drawing.Dispose();
        _folder.Dispose();
    }

    private static CancellationToken None => TestContext.Current.CancellationToken;

    private Task<Picture> Read(string path, int width = 400, int height = 400) => PictureReader.ReadAsync(_drawing, path, width, height, None);

    [Fact]
    public async Task A_large_picture_is_decoded_at_the_size_it_is_shown()
    {
        var picture = await Read(SampleFiles.Picture(_folder.Combine("a.jpg"), 3000, 1500));

        Assert.Equal((3000, 1500), (picture.Width, picture.Height));
        Assert.Equal((400, 200), (picture.Image.PixelWidth, picture.Image.PixelHeight));
        Assert.True(picture.Image.IsFrozen);
        Assert.False(picture.IsTransparent);
    }

    [Fact]
    public async Task A_small_picture_is_not_made_larger()
    {
        var picture = await Read(SampleFiles.Picture(_folder.Combine("a.png"), 40, 20));
        Assert.Equal(40, picture.Image.PixelWidth);
    }

    [Theory]
    [InlineData(1, 0.05, 0.5, true)]
    [InlineData(2, 0.05, 0.5, false)] // mirrored
    [InlineData(3, 0.05, 0.5, false)] // upside down
    [InlineData(6, 0.5, 0.05, true)] // the camera was turned to the right
    [InlineData(8, 0.5, 0.05, false)]
    public async Task The_way_the_camera_was_held_counts(int orientation, double x, double y, bool isRed)
    {
        var picture = await Read(SampleFiles.Picture(_folder.Combine("a.jpg"), 1200, 600, (ushort)orientation));

        var isTurned = orientation >= 5;
        Assert.Equal(isTurned ? (600, 1200) : (1200, 600), (picture.Width, picture.Height));
        Assert.Equal(isTurned ? (200, 400) : (400, 200), (picture.Image.PixelWidth, picture.Image.PixelHeight));
        var colour = SampleFiles.PixelAt(picture.Image, x, y);
        Assert.Equal(isRed, colour.R > colour.B);
    }

    [Fact]
    public async Task Transparency_is_seen_only_when_it_is_there()
    {
        Assert.True((await Read(SampleFiles.Picture(_folder.Combine("a.png"), 50, 50, alpha: 100))).IsTransparent);
        Assert.False((await Read(SampleFiles.Picture(_folder.Combine("b.png"), 50, 50))).IsTransparent);
    }

    [Theory]
    [InlineData("a.gif")]
    [InlineData("a.tif")]
    public async Task Other_formats(string name) => Assert.Equal(60, (await Read(SampleFiles.Picture(_folder.Combine(name), 60, 30))).Width);

    [Fact]
    public async Task A_picture_that_claims_to_be_enormous_is_refused_before_it_is_decoded()
    {
        var bytes = File.ReadAllBytes(SampleFiles.Picture(_folder.Combine("a.png"), 10, 10));

        // Width and height stand in the first part of a PNG file, followed by a checksum.
        byte[] size = [0, 0, 0xEA, 0x60, 0, 0, 0xEA, 0x60];
        size.CopyTo(bytes, 16);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(29), Crc(bytes.AsSpan(12, 17)));

        var problem = await Assert.ThrowsAsync<PreviewProblemException>(() => Read(Write("stor.png", bytes)));
        Assert.Contains("stort", problem.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// Both kept a processor busy in the window's own process for more than 40 seconds when this was written, and there
    /// was no way to stop them. Which limit they meet first, the time or the memory, depends on how fast the computer is.
    /// </summary>
    [Theory]
    [InlineData("passes.jpg")]
    [InlineData("frames.gif")]
    public async Task A_picture_that_takes_forever_is_given_up_on(string name)
    {
        var path = _folder.Combine(name);
        _ = name == "passes.jpg" ? HostilePicture.ManyPasses(path, 16000, 4000) : HostilePicture.ManyFrames(path, 2_000_000);
        // Short, because the frames also fill the memory the process may have, and that has another answer.
        using var drawing = Drawings.Host(DrawingLimits.Usual with { Longest = TimeSpan.FromSeconds(2) });
        SampleFiles.Picture(_folder.Combine("a.png"), 40, 20);
        await ReadSmall(drawing);
        var process = drawing.ProcessId!.Value;
        var clock = Stopwatch.StartNew();

        var problem = await Assert.ThrowsAsync<PreviewProblemException>(() => PictureReader.ReadAsync(drawing, path, 400, 400, None));

        Assert.Contains(problem.Message, new[] { "Billedet tager for lang tid at læse.", "Billedet er for stort til at blive vist her." });
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(15), $"{clock.Elapsed}");
        if (problem.Message.Contains("tid", StringComparison.Ordinal))
        {
            await Drawings.WaitUntilGoneAsync(process);
        }

        // Nothing goes on in the background, and the next picture is not kept waiting.
        Assert.Equal(40, (await ReadSmall(drawing)).Width);

        // The two seconds also cover starting the process, and that can take longer while all the other tests run.
        async Task<Picture> ReadSmall(DrawingHost host)
        {
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    return await PictureReader.ReadAsync(host, _folder.Combine("a.png"), 400, 400, None);
                }
                catch (PreviewProblemException e) when (attempt < 5 && e.InnerException is DrawingException { Problem: DrawingProblem.TookTooLong })
                {
                }
            }
        }
    }

    [Fact]
    public async Task A_picture_is_never_larger_than_what_fits_in_an_answer()
    {
        var picture = await Read(SampleFiles.Picture(_folder.Combine("a.png"), 3000, 3000), 100_000, 100_000);
        Assert.Equal((3000, 3000), (picture.Width, picture.Height));
        Assert.InRange((long)picture.Image.PixelWidth * picture.Image.PixelHeight, 1, DrawingLimits.MostPixels);
    }

    [Fact]
    public async Task The_largest_picture_in_an_icon_is_the_one_shown()
    {
        // An icon file is a list of small pictures. These are PNG files as they are.
        byte[][] pictures = [.. new[] { 16, 64, 32 }.Select(side => File.ReadAllBytes(SampleFiles.Picture(_folder.Combine($"{side}.png"), side, side)))];
        var icon = new List<byte> { 0, 0, 1, 0, (byte)pictures.Length, 0 };
        var at = 6 + (16 * pictures.Length);
        foreach (var (side, bytes) in new byte[] { 16, 64, 32 }.Zip(pictures))
        {
            icon.AddRange([side, side, 0, 0, 1, 0, 32, 0, .. BitConverter.GetBytes(bytes.Length), .. BitConverter.GetBytes(at)]);
            at += bytes.Length;
        }

        var picture = await Read(Write("a.ico", [.. icon, .. pictures.SelectMany(bytes => bytes)]));
        Assert.Equal((64, 64), (picture.Width, picture.Image.PixelWidth));
    }

    [Fact]
    public async Task Broken_pictures_give_a_problem_and_nothing_else()
    {
        byte[][] files = [File.ReadAllBytes(SampleFiles.Picture(_folder.Combine("a.png"), 60, 60)), File.ReadAllBytes(SampleFiles.Picture(_folder.Combine("a.jpg"), 60, 60)), File.ReadAllBytes(SampleFiles.Picture(_folder.Combine("a.gif"), 60, 60))];
        var random = new Random(2);
        for (var round = 0; round < 300; round++)
        {
            var bytes = (byte[])files[round % files.Length].Clone();
            for (var i = 0; i < 5; i++)
            {
                bytes[random.Next(bytes.Length)] = (byte)random.Next(256);
            }

            try
            {
                await Read(Write("b", bytes), 100, 100);
            }
            catch (PreviewProblemException)
            {
            }
        }

        var problem = await Assert.ThrowsAsync<PreviewProblemException>(() => Read(Write("c", "ikke et billede"u8.ToArray()), 100, 100));
        Assert.Contains("billedformat", problem.Message, StringComparison.Ordinal);
    }

    private string Write(string name, byte[] bytes)
    {
        File.WriteAllBytes(_folder.Combine(name), bytes);
        return _folder.Combine(name);
    }

    private static uint Crc(ReadOnlySpan<byte> bytes)
    {
        var crc = uint.MaxValue;
        foreach (var value in bytes)
        {
            crc ^= value;
            for (var i = 0; i < 8; i++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1;
            }
        }

        return ~crc;
    }
}
