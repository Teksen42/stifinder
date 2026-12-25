using Stifinder.Preview.Readers;

namespace Stifinder.Preview.Tests.Readers;

public sealed class PictureReaderTests : IDisposable
{
    private readonly TempFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    private static Picture Read(string path, int width = 400, int height = 400)
    {
        using var stream = File.OpenRead(path);
        return PictureReader.Read(stream, width, height);
    }

    [Fact]
    public void A_large_picture_is_decoded_at_the_size_it_is_shown()
    {
        var picture = Read(SampleFiles.Picture(_folder.Combine("a.jpg"), 3000, 1500));

        Assert.Equal((3000, 1500), (picture.Width, picture.Height));
        Assert.Equal((400, 200), (picture.Image.PixelWidth, picture.Image.PixelHeight));
        Assert.True(picture.Image.IsFrozen);
        Assert.False(picture.IsTransparent);
    }

    [Fact]
    public void A_small_picture_is_not_made_larger()
    {
        var picture = Read(SampleFiles.Picture(_folder.Combine("a.png"), 40, 20));
        Assert.Equal(40, picture.Image.PixelWidth);
    }

    [Theory]
    [InlineData(1, 0.05, 0.5, true)]
    [InlineData(2, 0.05, 0.5, false)] // mirrored
    [InlineData(3, 0.05, 0.5, false)] // upside down
    [InlineData(6, 0.5, 0.05, true)] // the camera was turned to the right
    [InlineData(8, 0.5, 0.05, false)]
    public void The_way_the_camera_was_held_counts(int orientation, double x, double y, bool isRed)
    {
        var picture = Read(SampleFiles.Picture(_folder.Combine("a.jpg"), 1200, 600, (ushort)orientation));

        var isTurned = orientation >= 5;
        Assert.Equal(isTurned ? (600, 1200) : (1200, 600), (picture.Width, picture.Height));
        Assert.Equal(isTurned ? (200, 400) : (400, 200), (picture.Image.PixelWidth, picture.Image.PixelHeight));
        var colour = SampleFiles.PixelAt(picture.Image, x, y);
        Assert.Equal(isRed, colour.R > colour.B);
    }

    [Fact]
    public void Transparency_is_seen_only_when_it_is_there()
    {
        Assert.True(Read(SampleFiles.Picture(_folder.Combine("a.png"), 50, 50, alpha: 100)).IsTransparent);
        Assert.False(Read(SampleFiles.Picture(_folder.Combine("b.png"), 50, 50)).IsTransparent);
    }

    [Theory]
    [InlineData("a.gif")]
    [InlineData("a.tif")]
    public void Other_formats(string name) => Assert.Equal(60, Read(SampleFiles.Picture(_folder.Combine(name), 60, 30)).Width);

    [Fact]
    public void A_picture_that_claims_to_be_enormous_is_refused_before_it_is_decoded()
    {
        var bytes = File.ReadAllBytes(SampleFiles.Picture(_folder.Combine("a.png"), 10, 10));

        // Width and height stand in the first part of a PNG file, followed by a checksum.
        byte[] size = [0, 0, 0xEA, 0x60, 0, 0, 0xEA, 0x60];
        size.CopyTo(bytes, 16);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(29), Crc(bytes.AsSpan(12, 17)));

        var problem = Assert.Throws<PreviewProblemException>(() => PictureReader.Read(new MemoryStream(bytes), 400, 400));
        Assert.Contains("stort", problem.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Broken_pictures_give_a_problem_and_nothing_else()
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
                PictureReader.Read(new MemoryStream(bytes), 100, 100);
            }
            catch (PreviewProblemException)
            {
            }
        }

        Assert.Throws<PreviewProblemException>(() => PictureReader.Read(new MemoryStream("ikke et billede"u8.ToArray()), 100, 100));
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
