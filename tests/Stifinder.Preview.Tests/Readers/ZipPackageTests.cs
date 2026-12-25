using System.IO.Compression;
using System.Text;
using Stifinder.Preview.Readers;

namespace Stifinder.Preview.Tests.Readers;

public sealed class ZipPackageTests : IDisposable
{
    private readonly TempFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    private static CancellationToken None => TestContext.Current.CancellationToken;

    [Fact]
    public void Lists_names_sizes_and_folders()
    {
        var path = OfficeFiles.Zip(_folder.Combine("a.zip"), ("Rødgrød/æble.txt", "hej med dig"), ("tom.txt", ""));
        using (var archive = ZipFile.Open(path, ZipArchiveMode.Update))
        {
            archive.CreateEntry("mappe/");
        }

        using var stream = File.OpenRead(path);
        var package = ZipPackage.Open(stream, 100, None);

        Assert.Equal(3, package.TotalItems);
        Assert.Equal(["Rødgrød/æble.txt", "tom.txt", "mappe/"], package.Items.Select(item => item.Name));
        Assert.Equal(11, package.Items[0].Size);
        Assert.True(package.Items[2].IsFolder);
        Assert.Equal(DateTime.Now.Year, package.Items[0].Modified!.Value.Year);
        using var reader = new StreamReader(package.OpenItem(package.Items[0], 1000));
        Assert.Equal("hej med dig", reader.ReadToEnd());
    }

    [Fact]
    public void Stops_at_the_most_it_was_asked_for_but_knows_the_total()
    {
        var path = OfficeFiles.Zip(_folder.Combine("a.zip"), [.. Enumerable.Range(0, 500).Select(i => ($"{i}.txt", "x"))]);
        using var stream = File.OpenRead(path);
        var package = ZipPackage.Open(stream, 20, None);
        Assert.Equal(20, package.Items.Count);
        Assert.Equal(500, package.TotalItems);
    }

    [Fact]
    public void Old_danish_names_are_read()
    {
        var path = _folder.Combine("gammel.zip");
        using (var stream = File.Create(path))
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, false, CodePagesEncodingProvider.Instance.GetEncoding(850)))
        {
            archive.CreateEntry("Blåbærgrød.txt");
        }

        using var read = File.OpenRead(path);
        Assert.Equal("Blåbærgrød.txt", ZipPackage.Open(read, 10, None).Items[0].Name);
    }

    [Fact]
    public void A_bomb_is_stopped_at_the_limit()
    {
        var path = _folder.Combine("bombe.zip");
        using (var archive = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            using var entry = archive.CreateEntry("stor.bin", CompressionLevel.SmallestSize).Open();
            var zeros = new byte[1024 * 1024];
            for (var i = 0; i < 40; i++)
            {
                entry.Write(zeros);
            }
        }

        using var stream = File.OpenRead(path);
        var package = ZipPackage.Open(stream, 10, None);
        using var item = package.OpenItem(package.Items[0], 5 * 1024 * 1024);

        Assert.Throws<LimitReachedException>(() => item.CopyTo(Stream.Null));
    }

    [Fact]
    public void Broken_files_give_invalid_data_and_nothing_else()
    {
        var good = File.ReadAllBytes(OfficeFiles.Zip(_folder.Combine("a.zip"), ("en.txt", new string('x', 500)), ("to.txt", "abc")));
        var random = new Random(11);
        for (var round = 0; round < 400; round++)
        {
            var bytes = (byte[])good.Clone();
            for (var i = 0; i < 6; i++)
            {
                bytes[random.Next(bytes.Length)] = (byte)random.Next(256);
            }

            if (round % 3 == 0)
            {
                bytes = bytes[..random.Next(bytes.Length)];
            }

            try
            {
                var package = ZipPackage.Open(new MemoryStream(bytes), 100, None);
                foreach (var item in package.Items)
                {
                    using var content = package.OpenItem(item, 10_000);
                    content.CopyTo(Stream.Null);
                }
            }
            catch (Exception e) when (e is InvalidDataException or PreviewProblemException)
            {
            }
        }

        Assert.Throws<InvalidDataException>(() => ZipPackage.Open(new MemoryStream([]), 10, None));
        Assert.Throws<InvalidDataException>(() => ZipPackage.Open(new MemoryStream("ikke en zip"u8.ToArray()), 10, None));
    }

    [Fact]
    public void Names_cannot_hide_their_ending()
    {
        var path = OfficeFiles.Zip(_folder.Combine("a.zip"), ("cv\u202Efdp.exe", "x"));
        using var stream = File.OpenRead(path);
        Assert.Equal("cvfdp.exe", ZipPackage.Open(stream, 10, None).Items[0].Name);
    }
}
