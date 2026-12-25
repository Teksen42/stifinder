using Stifinder.App.Text;

namespace Stifinder.App.Tests;

public sealed class OnScreenTests
{
    private static readonly DateTime Now = new(2026, 12, 25, 14, 0, 0, DateTimeKind.Local);

    [Theory]
    [InlineData(0, "0 filer")]
    [InlineData(1, "1 fil")]
    [InlineData(42, "42 filer")]
    [InlineData(1240, "1.240 filer")]
    public void Count_uses_the_right_form(int count, string expected) =>
        Assert.Equal(expected, OnScreen.Count(count, "fil", "filer"));

    [Theory]
    [InlineData(0, "0 byte")]
    [InlineData(812, "812 byte")]
    [InlineData(1024, "1 KB")]
    [InlineData(24_900, "24 KB")]
    [InlineData(1_300_000, "1,2 MB")]
    [InlineData(48_000_000, "46 MB")]
    [InlineData(5_600_000_000, "5,2 GB")]
    public void Size_is_short_and_danish(long bytes, string expected) => Assert.Equal(expected, OnScreen.Size(bytes));

    [Theory]
    [InlineData("2026-12-25T13:59:40", "Lige nu")]
    [InlineData("2026-12-25T09:05:00", "I dag 09.05")]
    [InlineData("2026-12-24T18:30:00", "I går 18.30")]
    [InlineData("2026-11-03T10:15:00", "3. nov. 10.15")]
    [InlineData("2025-11-03T10:15:00", "3. nov. 2025")]
    public void When_is_close_to_how_people_say_it(string local, string expected) =>
        Assert.Equal(expected, OnScreen.When(DateTime.SpecifyKind(DateTime.Parse(local, null), DateTimeKind.Local).ToUniversalTime(), Now));

    [Fact]
    public void A_time_in_the_future_is_shown_as_a_date() =>
        Assert.Equal("1. jan. 2027", OnScreen.When(new DateTime(2027, 1, 1, 12, 0, 0, DateTimeKind.Local).ToUniversalTime(), Now));

    // The end of a period is the first moment after it.
    [Theory]
    [InlineData("2026-12-23", "2026-12-24", "i går")]
    [InlineData("2026-12-24", "2026-12-25", "i dag")]
    [InlineData("2026-12-20", "2026-12-21", "20. dec.")]
    [InlineData("2025-12-20", "2025-12-21", "20. dec. 2025")]
    [InlineData("2026-12-14", "2026-12-21", "14. dec. til 20. dec.")]
    [InlineData("2025-12-29", "2026-01-05", "29. dec. 2025 til 4. jan. 2026")]
    [InlineData("2025-06-01", "2025-09-01", "1. jun. til 31. aug. 2025")]
    [InlineData("2026-11-01", "2026-12-01", "november")]
    [InlineData("2024-02-01", "2024-03-01", "februar 2024")]
    [InlineData("2025-01-01", "2026-01-01", "2025")]
    [InlineData("2026-12-24T08:00", "2026-12-24T12:30", "i dag")]
    [InlineData("2026-12-01", null, "siden 1. dec.")]
    [InlineData(null, "2026-12-01", "før 1. dec.")]
    [InlineData(null, "2025-01-01", "før 1. jan. 2025")]
    public void A_period_is_written_with_its_last_day(string? from, string? to, string expected) =>
        Assert.Equal(expected, OnScreen.Period(Utc(from), Utc(to), new DateTime(2026, 12, 24, 15, 0, 0, DateTimeKind.Local)));

    private static DateTime? Utc(string? local) => local is null
        ? null
        : DateTime.SpecifyKind(DateTime.Parse(local, System.Globalization.CultureInfo.InvariantCulture), DateTimeKind.Local).ToUniversalTime();

    [Theory]
    [InlineData(null, null, null)]
    [InlineData(5 * Mb, null, "over 5 MB")]
    [InlineData(null, 1024 * Mb, "under 1 GB")]
    [InlineData(5 * Mb, 1024 * Mb, "mellem 5 MB og 1 GB")]
    [InlineData(10 * Mb, 50 * Mb, "mellem 10 og 50 MB")]
    [InlineData(1536 * Mb, 2560 * Mb, "mellem 1,5 og 2,5 GB")]
    [InlineData(4 * Mb, 4 * Mb, "4 MB")]
    [InlineData(null, 0L, "tomme")]
    [InlineData(0L, 0L, "tomme")]
    public void The_size_asked_for_is_said_in_words(long? min, long? max, string? expected) => Assert.Equal(expected, OnScreen.SizeRange(min, max));

    private const long Mb = 1024 * 1024;
}
