using Stifinder.Core.Model;
using Stifinder.Preview.Content;

namespace Stifinder.Preview.Tests.Content;

public sealed class DanishTextTests
{
    private static readonly DateTime Now = new(2026, 12, 25, 14, 30, 0, DateTimeKind.Local);

    [Theory]
    [InlineData(0, "0 byte")]
    [InlineData(1, "1 byte")]
    [InlineData(1023, "1.023 byte")]
    [InlineData(1024, "1 KB")]
    [InlineData(1536, "1,5 KB")]
    [InlineData(153_600, "150 KB")]
    [InlineData(1_300_000, "1,2 MB")]
    [InlineData(5_368_709_120, "5 GB")]
    public void Sizes(long bytes, string expected) => Assert.Equal(expected, DanishText.Size(bytes));

    [Theory]
    [InlineData("2026-12-25 09:05", "i dag kl. 09:05")]
    [InlineData("2026-12-24 23:59", "i går kl. 23:59")]
    [InlineData("2026-03-01 08:00", "1. marts kl. 08:00")]
    [InlineData("2025-05-17 08:00", "17. maj 2025")]
    [InlineData("2027-01-02 08:00", "2. januar 2027")]
    [InlineData("1601-01-01 01:00", "ukendt")]
    public void Times(string time, string expected) =>
        Assert.Equal(expected, DanishText.Time(DateTime.Parse(time, System.Globalization.CultureInfo.InvariantCulture), Now));

    [Theory]
    [InlineData(4.2, "0:04")]
    [InlineData(204, "3:24")]
    [InlineData(3725, "1:02:05")]
    public void Durations(double seconds, string expected) => Assert.Equal(expected, DanishText.Duration(TimeSpan.FromSeconds(seconds)));

    [Fact]
    public void Counts()
    {
        Assert.Equal("1 fil", DanishText.Count(1, "fil", "filer"));
        Assert.Equal("0 filer", DanishText.Count(0, "fil", "filer"));
        Assert.Equal("12.345 filer", DanishText.Count(12345, "fil", "filer"));
    }

    [Theory]
    [InlineData("docx", FileKind.Document, "Word-dokument")]
    [InlineData("xlsx", FileKind.Spreadsheet, "Excel-regneark")]
    [InlineData("cs", FileKind.Code, "C#-kode")]
    [InlineData("jpg", FileKind.Image, "JPEG-billede")]
    [InlineData("mp3", FileKind.Audio, "MP3-lyd")]
    [InlineData("rar", FileKind.Archive, "RAR-arkiv")]
    [InlineData("xyz", FileKind.Other, "XYZ-fil")]
    [InlineData("", FileKind.Other, "Fil")]
    [InlineData("", FileKind.Folder, "Mappe")]
    public void Types(string extension, FileKind kind, string expected) => Assert.Equal(expected, DanishText.Type(extension, kind));
}
