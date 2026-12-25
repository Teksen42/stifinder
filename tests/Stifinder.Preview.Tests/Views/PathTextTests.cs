using Stifinder.Preview.Views;

namespace Stifinder.Preview.Tests.Views;

public sealed class PathTextTests
{
    [Theory]
    [InlineData(100, @"C:\Users\anders\Dokumenter\Bolig")]
    [InlineData(20, @"…\Dokumenter\Bolig")]
    [InlineData(10, @"…\Bolig")]
    [InlineData(2, @"…\Bolig")]
    public void The_end_of_the_path_is_what_stays(int letters, string expected) =>
        Assert.Equal(expected, PathText.Shorten(@"C:\Users\anders\Dokumenter\Bolig", text => text.Length <= letters));

    [Fact]
    public void A_drive_is_left_as_it_is() => Assert.Equal(@"C:\", PathText.Shorten(@"C:\", _ => false));
}
