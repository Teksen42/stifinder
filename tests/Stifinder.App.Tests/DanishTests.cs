using Stifinder.App.Text;

namespace Stifinder.App.Tests;

public sealed class DanishTests
{
    private static readonly DateTime Now = new(2026, 12, 25, 14, 0, 0, DateTimeKind.Local);

    [Theory]
    [InlineData(0, "0 filer")]
    [InlineData(1, "1 fil")]
    [InlineData(42, "42 filer")]
    [InlineData(1240, "1.240 filer")]
    public void Count_uses_the_right_form(int count, string expected) =>
        Assert.Equal(expected, Danish.Count(count, "fil", "filer"));

    [Theory]
    [InlineData(0, "0 byte")]
    [InlineData(812, "812 byte")]
    [InlineData(1024, "1 KB")]
    [InlineData(24_900, "24 KB")]
    [InlineData(1_300_000, "1,2 MB")]
    [InlineData(48_000_000, "46 MB")]
    [InlineData(5_600_000_000, "5,2 GB")]
    public void Size_is_short_and_danish(long bytes, string expected) => Assert.Equal(expected, Danish.Size(bytes));

    [Theory]
    [InlineData("2026-12-25T13:59:40", "Lige nu")]
    [InlineData("2026-12-25T09:05:00", "I dag 09.05")]
    [InlineData("2026-12-24T18:30:00", "I går 18.30")]
    [InlineData("2026-11-03T10:15:00", "3. nov. 10.15")]
    [InlineData("2025-11-03T10:15:00", "3. nov. 2025")]
    public void When_is_close_to_how_people_say_it(string local, string expected) =>
        Assert.Equal(expected, Danish.When(DateTime.SpecifyKind(DateTime.Parse(local, null), DateTimeKind.Local).ToUniversalTime(), Now));

    [Fact]
    public void A_time_in_the_future_is_shown_as_a_date() =>
        Assert.Equal("1. jan. 2027", Danish.When(new DateTime(2027, 1, 1, 12, 0, 0, DateTimeKind.Local).ToUniversalTime(), Now));
}
