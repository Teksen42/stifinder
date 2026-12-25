using Stifinder.Core.Model;
using Stifinder.Preview.Content;

namespace Stifinder.Preview.Tests.Content;

[Collection(InEnglish.Name)]
public sealed class EnglishTests
{
    private static readonly DateTime Now = new(2026, 12, 25, 14, 30, 0, DateTimeKind.Local);

    [Theory]
    [InlineData("docx", FileKind.Document, "Word document")]
    [InlineData("jpg", FileKind.Image, "JPEG picture")]
    [InlineData("mp3", FileKind.Audio, "MP3 audio")]
    [InlineData("xyz", FileKind.Other, "XYZ file")]
    [InlineData("", FileKind.Other, "File")]
    [InlineData("", FileKind.Folder, "Folder")]
    public void Types(string extension, FileKind kind, string expected) => Assert.Equal(expected, OnScreen.Type(extension, kind));

    [Theory]
    [InlineData("2026-12-25 09:05", "today, 09:05")]
    [InlineData("2026-03-01 08:00", "1 March, 08:00")]
    [InlineData("2025-05-17 08:00", "17 May 2025")]
    [InlineData("1601-01-01 01:00", "unknown")]
    public void Times(string time, string expected) =>
        Assert.Equal(expected, OnScreen.Time(DateTime.Parse(time, System.Globalization.CultureInfo.InvariantCulture), Now));

    [Fact]
    public void Sizes_and_counts()
    {
        Assert.Equal("1 byte", OnScreen.Size(1));
        Assert.Equal("1,023 bytes", OnScreen.Size(1023));
        Assert.Equal("1.5 KB", OnScreen.Size(1536));
        Assert.Equal("12,345 files", OnScreen.Files(12345));
    }
}
