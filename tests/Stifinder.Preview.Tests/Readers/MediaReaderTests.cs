using Stifinder.Preview.Readers;

namespace Stifinder.Preview.Tests.Readers;

public sealed class MediaReaderTests : IDisposable
{
    private readonly TempFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    [Fact]
    public async Task Length_of_a_sound()
    {
        var facts = await MediaReader.ReadAsync(SampleFiles.Sound(_folder.Combine("a.wav"), 2.5), isVideo: false, TestContext.Current.CancellationToken);
        Assert.Equal(2.5, facts.Duration!.Value.TotalSeconds, 0.1);
    }

    [Fact]
    public async Task A_broken_video_has_no_length_and_does_not_throw()
    {
        var facts = await MediaReader.ReadAsync(_folder.Write("a.mp4", "nej"), isVideo: true, TestContext.Current.CancellationToken);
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
