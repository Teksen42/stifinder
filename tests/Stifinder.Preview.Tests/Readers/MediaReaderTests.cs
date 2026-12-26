using System.Runtime.InteropServices;
using Stifinder.Core.Drawing;
using Stifinder.Preview.Readers;
using Stifinder.Preview.Tests.Drawing;
using Windows.Storage;
using Windows.Storage.FileProperties;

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
        var sound = SampleFiles.Sound(_folder.Combine("a.wav"), 2.5);
        var facts = await Drawings.AskUntilAnsweredAsync(
            () => MediaReader.ReadAsync(_drawing, sound, isVideo: false, TestContext.Current.CancellationToken),
            answer => answer?.Duration is not null);
        Assert.Equal(2.5, facts!.Duration!.Value.TotalSeconds, 0.1);
    }

    [Fact]
    public async Task The_cover_and_the_names_in_a_piece_of_music()
    {
        var music = SampleFiles.Music(_folder.Combine("a.mp3"), "Titel \u00e6\u00f8\u00e5", "Kunstner", SampleFiles.Picture(_folder.Combine("a.jpg"), 300, 300));

        // It is Windows that takes the cover out of the file. Asked directly, without our program in between, it tells
        // whether it does that here. It is asked first, because the program only waits four seconds, and the first cover
        // takes longer than that on a busy computer.
        var answer = await WhatWindowsShowsForAsync(music);

        var facts = await MediaReader.ReadAsync(_drawing, music, isVideo: false, TestContext.Current.CancellationToken);
        Assert.Equal(("Titel \u00e6\u00f8\u00e5", "Kunstner"), (facts!.Title, facts.Artist));

        Assert.SkipUnless(answer == nameof(ThumbnailType.Image), $"Windows finder ikke coveret i musik p\u00e5 denne computer. Svaret var {answer}. \"Icon\" er det ogs\u00e5, n\u00e5r Windows er sat til altid at vise ikoner og aldrig miniaturer.");
        Assert.NotNull(facts.Still);
        Assert.InRange(facts.Still.PixelWidth, 200, 800);
    }

    /// <summary>"Icon" is what Windows answers when it has nothing better, or is set to always show icons and never pictures.</summary>
    private static async Task<string> WhatWindowsShowsForAsync(string path)
    {
        try
        {
            var file = await StorageFile.GetFileFromPathAsync(path);
            using var picture = await file.GetThumbnailAsync(ThumbnailMode.MusicView, 800);
            return picture?.Type.ToString() ?? "ingenting";
        }
        catch (COMException e)
        {
            return $"fejl {e.HResult:X8}";
        }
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
