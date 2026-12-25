using Stifinder.Core.Model;
using Stifinder.Preview.Files;

namespace Stifinder.Preview.Tests.Files;

public sealed class DiskFilesTests : IDisposable
{
    private readonly TempFolder _folder = new();
    private readonly DiskFiles _files = new();

    public void Dispose() => _folder.Dispose();

    [Fact]
    public void Look_reads_the_facts_of_a_file()
    {
        var path = _folder.Write("Lejekontrakt.PDF", "12345");

        var item = _files.Look(path);

        Assert.NotNull(item);
        Assert.Equal("Lejekontrakt.PDF", item.Name);
        Assert.Equal(_folder.Path, item.Directory);
        Assert.Equal("pdf", item.Extension);
        Assert.Equal(FileKind.Pdf, item.Kind);
        Assert.Equal(5, item.Size);
        Assert.False(item.IsCloudOnly);
        Assert.Equal(File.GetLastWriteTime(path), item.Modified);
    }

    [Fact]
    public void Look_knows_a_folder_and_a_drive_root()
    {
        var folder = Directory.CreateDirectory(_folder.Combine("Noter.med.punktum")).FullName;

        var item = _files.Look(folder + "\\");
        Assert.Equal(FileKind.Folder, item!.Kind);
        Assert.Equal("Noter.med.punktum", item.Name);
        Assert.Equal("", item.Extension);

        var root = _files.Look(Path.GetPathRoot(folder)!);
        Assert.Equal(FileKind.Folder, root!.Kind);
        Assert.NotEqual("", root.Name);
    }

    [Theory]
    [InlineData("findes-ikke.txt")]
    [InlineData(@"\\.\PhysicalDrive0")]
    [InlineData(@"\\?\GLOBALROOT\Device\Null")]
    [InlineData("C:relativ.txt")]
    [InlineData("bad\0name")]
    [InlineData("   ")]
    public void Look_gives_null_for_what_is_not_there_or_not_a_file(string path) => Assert.Null(_files.Look(path));

    [Theory]
    [InlineData(0x400000, true)]
    [InlineData(0x40000, true)]
    [InlineData(0x1000, true)]
    [InlineData(0x80 | 0x400000, true)]
    [InlineData(0x80, false)]
    [InlineData(0x80000, false)] // pinned: always kept on this computer
    [InlineData(0x100000, false)] // unpinned, but still here
    public void Cloud_only_is_read_from_the_attributes(int attributes, bool expected) =>
        Assert.Equal(expected, CloudFiles.IsCloudOnly((FileAttributes)attributes));

    [Fact]
    public void An_offline_file_is_seen_but_never_opened()
    {
        var path = _folder.Write("sky.txt", "hemmelig");
        File.SetAttributes(path, FileAttributes.Offline);

        Assert.True(_files.Look(path)!.IsCloudOnly);
        Assert.Throws<CloudOnlyException>(() => _files.OpenRead(path));
    }

    [Fact]
    public void An_open_file_can_still_be_written_renamed_and_deleted()
    {
        var path = _folder.Write("a.txt", "hej");
        using var stream = _files.OpenRead(path);

        File.AppendAllText(path, " med dig");
        File.Move(path, _folder.Combine("b.txt"));
        File.Delete(_folder.Combine("b.txt"));

        Assert.False(File.Exists(_folder.Combine("b.txt")));
        Assert.Equal((byte)'h', stream.ReadByte());
    }

    [Fact]
    public void A_file_someone_else_is_writing_can_be_read()
    {
        var path = _folder.Combine("log.txt");
        using var writer = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read);
        writer.Write("linje"u8);
        writer.Flush();

        using var stream = _files.OpenRead(path);

        Assert.Equal((byte)'l', stream.ReadByte());
    }

    [Fact]
    public void Very_long_paths_work()
    {
        var folder = _folder.Path;
        while (folder.Length < 300)
        {
            folder = Path.Combine(folder, new string('m', 40));
        }

        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "lang.txt");
        File.WriteAllText(path, "x");

        Assert.Equal(1, _files.Look(path)!.Size);
        using var stream = _files.OpenRead(path);
        Assert.Equal((byte)'x', stream.ReadByte());
    }
}
