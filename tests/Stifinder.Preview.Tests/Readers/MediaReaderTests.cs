using Stifinder.Core.Drawing;
using Stifinder.Preview.Readers;
using Stifinder.Preview.Tests.Drawing;

namespace Stifinder.Preview.Tests.Readers;

public sealed class MediaReaderTests : IDisposable
{
    private readonly TempFolder _folder = new();

    private readonly DrawingHost _drawing = Drawings.Host();

    public void Dispose()
    {
        _drawing.Dispose();
        _folder.Dispose();
    }

    [Fact]
    public async Task Length_of_a_sound()
    {
        var facts = await MediaReader.ReadAsync(_drawing, SampleFiles.Sound(_folder.Combine("a.wav"), 2.5), isVideo: false, TestContext.Current.CancellationToken);
        Assert.Equal(2.5, facts!.Duration!.Value.TotalSeconds, 0.1);
    }

    [Fact]
    public async Task The_cover_and_the_names_in_a_piece_of_music()
    {
        var facts = await MediaReader.ReadAsync(_drawing, SampleFiles.Music(_folder.Combine("a.mp3"), "Titel \u00e6\u00f8\u00e5", "Kunstner", SampleFiles.Picture(_folder.Combine("a.jpg"), 300, 300)), isVideo: false, TestContext.Current.CancellationToken);
        Assert.Equal(("Titel \u00e6\u00f8\u00e5", "Kunstner"), (facts!.Title, facts.Artist));
        Assert.NotNull(facts.Still);
        Assert.InRange(facts.Still.PixelWidth, 200, 800);
    }

    [Fact]
    public async Task A_broken_video_has_no_length_and_does_not_throw()
    {
        var facts = await MediaReader.ReadAsync(_drawing, _folder.Write("a.mp4", "nej"), isVideo: true, TestContext.Current.CancellationToken);
        Assert.NotNull(facts);
        Assert.Null(facts.Duration);
    }

    [Theory]
    [InlineData("<asx version=\"3.0\"><entry><ref href=\"http://example.com/\"/></entry></asx>", false)]
    [InlineData("#EXTM3U\nhttp://example.com/x.mp3", false)]
    [InlineData("[playlist]\nFile1=http://example.com/", false)]
    [InlineData("ID3\u0004\u0000\u0000\u0000\u0000", true)]
    public void A_list_of_addresses_dressed_as_music_is_not_played(string start, bool isPlayable) =>
        Assert.Equal(isPlayable, MediaReader.IsPlayable(System.Text.Encoding.Latin1.GetBytes(start)));
}
