using Stifinder.Preview.Files;

namespace Stifinder.Preview.Tests.Files;

public sealed class WindowsIconTests
{
    [Theory]
    [InlineData("txt", false)]
    [InlineData("endelse-som-ingen-kender", false)]
    [InlineData("", false)]
    [InlineData("", true)]
    public void Every_kind_of_file_has_an_icon(string extension, bool isFolder)
    {
        var icon = WindowsIcon.For(extension, isFolder);
        Assert.NotNull(icon);
        Assert.True(icon.IsFrozen);
        Assert.InRange(icon.PixelWidth, 32, 256);
        Assert.Same(icon, WindowsIcon.For(extension, isFolder));
    }

    /// <summary>The loader asks from background threads, several at a time.</summary>
    [Fact]
    public async Task Many_can_ask_at_once()
    {
        var extensions = Enumerable.Range(0, 300).Select(i => $"ukendt{i}").ToList();

        var icons = await Task.WhenAll(extensions.Select(extension => Task.Run(() => WindowsIcon.For(extension, isFolder: false))));

        Assert.Equal(0, icons.Count(icon => icon is null));
    }
}
