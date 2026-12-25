using Stifinder.Core.Model;
using Stifinder.Safety.Tests.Support;

namespace Stifinder.Safety.Tests.Indexing;

/// <summary>Reading a file that is only in OneDrive would download it, one by one, until the disk is full.</summary>
public sealed class CloudOnlyTests : IDisposable
{
    private const string Word = "skyord";
    private readonly Sandbox _box = new();

    public void Dispose() => _box.Dispose();

    [Theory]
    [InlineData(".txt")]
    [InlineData(".pdf")]
    [InlineData(".docx")]
    [InlineData(".png")]
    [InlineData(".zip")]
    [InlineData("")]
    public async Task A_file_that_is_only_in_the_cloud_is_never_opened(string extension)
    {
        using var cloud = new CloudFolder(_box, Word, extension);

        await using var index = await IndexRun.CompleteAsync(_box, readImages: true);

        Assert.Equal(3, index.Snapshot().Count(file => !file.IsFolder));
        Assert.False(cloud.WereAllOpened);
    }

    [Fact]
    public async Task It_is_marked_as_only_in_the_cloud()
    {
        using var cloud = new CloudFolder(_box, Word);

        await using var index = await IndexRun.CompleteAsync(_box);

        Assert.All(cloud.Paths, path => Assert.Equal(ContentState.CloudOnly, index.Find(path)?.Content));
    }

    [Fact]
    public async Task It_has_no_text()
    {
        using var cloud = new CloudFolder(_box, Word);
        _box.Write("her.txt", Word);

        await using var index = await IndexRun.CompleteAsync(_box);

        Assert.Equal([index.Find(_box.In("her.txt"))!.Id], index.SearchContent([Word]).Keys);
        Assert.All(cloud.Paths, path => Assert.Null(index.GetText(index.Find(path)!.Id)));
    }

    [Fact]
    public async Task It_is_not_a_failure_that_somebody_else_has_it_open()
    {
        var path = _box.Write("kun i skyen.txt", Word);
        File.SetAttributes(path, FileAttributes.Offline);
        using var open = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        await using var index = await IndexRun.CompleteAsync(_box);

        Assert.Equal(ContentState.CloudOnly, index.Find(path)?.Content);
    }

    [Fact]
    public async Task It_is_read_when_OneDrive_has_fetched_it()
    {
        var path = _box.Write("hentet igen.txt", Word);
        File.SetAttributes(path, FileAttributes.Offline);
        await using var index = await IndexRun.CompleteAsync(_box);

        File.SetAttributes(path, FileAttributes.Normal);
        await index.RescanAsync(TestContext.Current.CancellationToken);
        await IndexRun.WaitAsync(index);

        Assert.Equal(ContentState.Indexed, index.Find(path)?.Content);
    }
}
