using Stifinder.Core.Windows;

namespace Stifinder.Core.Tests.Windows;

public sealed class RecycleGuardTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private RecycleBinInfo _bin = new(DriveType.Fixed, IsDisabled: false, MaxBytes: long.MaxValue);

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void An_ordinary_file_or_folder_is_fine()
    {
        var file = _temp.Write(@"mappe\a.txt", "abc");

        Assert.Null(Refusal(file));
        Assert.Null(Refusal(_temp.Combine("mappe")));
    }

    [Theory]
    [InlineData(DriveType.Network, "ligger på et netværksdrev")]
    [InlineData(DriveType.Removable, "ligger på et USB-stik eller et hukommelseskort")]
    [InlineData(DriveType.CDRom, "ligger på et drev, hvor papirkurven ikke kan bruges")]
    [InlineData(DriveType.Unknown, "ligger på et drev, hvor papirkurven ikke kan bruges")]
    public void Drives_without_a_bin_are_refused(DriveType type, string expected)
    {
        _bin = _bin with { Type = type };

        var refusal = Refusal(_temp.Write("a.txt"));

        Assert.NotNull(refusal);
        Assert.StartsWith("\"a.txt\" " + expected, refusal, StringComparison.Ordinal);
        Assert.EndsWith("Den er ikke rørt.", refusal, StringComparison.Ordinal);
    }

    [Fact]
    public void A_disabled_bin_is_refused()
    {
        _bin = _bin with { IsDisabled = true };

        Assert.Equal("Papirkurven er slået fra på drevet, så \"a.txt\" ville blive slettet for altid. Den er ikke rørt.", Refusal(_temp.Write("a.txt")));
    }

    [Fact]
    public void Something_larger_than_the_bin_is_refused_also_when_it_is_many_files_in_a_folder()
    {
        _bin = _bin with { MaxBytes = 10 };
        var small = _temp.Write(@"mappe\a.txt", "123456");
        _temp.Write(@"mappe\dyb\b.txt", "123456");
        var large = _temp.Write("stor.txt", "12345678901");

        Assert.Null(Refusal(small));
        Assert.Equal("\"stor.txt\" er for stor til papirkurven og ville blive slettet for altid. Den er ikke rørt.", Refusal(large));
        Assert.StartsWith("\"mappe\" er for stor", Refusal(_temp.Combine("mappe")), StringComparison.Ordinal);
    }

    /// <summary>Windows cannot put names this long in the bin, and offers to delete them instead.</summary>
    [Fact]
    public void Paths_that_are_too_long_for_the_bin_are_refused()
    {
        var deep = _temp.Combine("mappe");
        while (deep.Length < 270)
        {
            deep = Path.Combine(deep, new string('m', 50));
        }

        Directory.CreateDirectory(deep);

        Assert.Equal("\"mappe\" har for lange navne til papirkurven og ville blive slettet for altid. Den er ikke rørt.", Refusal(_temp.Combine("mappe")));
        Assert.StartsWith("\"mmm", Refusal(deep), StringComparison.Ordinal);
    }

    [Fact]
    public void Files_that_are_only_in_the_cloud_are_refused()
    {
        var online = _temp.Write(@"mappe\sky.txt");
        var guard = new RecycleGuard(_ => _bin, attributes => true);

        Assert.Equal("\"sky.txt\" ligger kun i OneDrive og ikke på computeren, så den kan ikke komme i papirkurven. Den er ikke rørt.", guard.Refusal(online));
        Assert.Equal("\"mappe\" har filer, der kun ligger i OneDrive og ikke på computeren, så den kan ikke komme i papirkurven. Den er ikke rørt.", guard.Refusal(_temp.Combine("mappe")));
    }

    [Fact]
    public void A_whole_drive_is_refused()
    {
        Assert.Equal("Et helt drev kan ikke lægges i papirkurven.", Refusal(@"C:\"));
    }

    /// <summary>Following the link could go round in circles, or count files that are not going anywhere.</summary>
    [Fact]
    public void Links_to_other_folders_are_not_followed()
    {
        _bin = _bin with { MaxBytes = 10 };
        _temp.Write(@"andet\stor.txt", "12345678901234567890");
        _temp.Write(@"mappe\a.txt", "1");
        Junction.Create(_temp.Combine(@"mappe\link"), _temp.Combine("andet"));
        Junction.Create(_temp.Combine(@"mappe\ring"), _temp.Combine("mappe"));

        Assert.Null(Refusal(_temp.Combine("mappe")));
        Assert.Null(Refusal(_temp.Combine(@"mappe\link")));
    }

    [Fact]
    public void This_computers_own_drive_has_a_bin()
    {
        var info = RecycleBinInfo.For(_temp.Path);

        Assert.Equal(new DriveInfo(Path.GetPathRoot(_temp.Path)!).DriveType, info.Type);
        Assert.InRange(info.MaxBytes, 1, new DriveInfo(Path.GetPathRoot(_temp.Path)!).TotalSize);
        Assert.False(info.IsDisabled);
    }

    /// <summary>Deleting something that is already in the bin is how it is emptied.</summary>
    [Theory]
    [InlineData(@"C:\$Recycle.Bin\S-1-5-21\$RABC.txt")]
    [InlineData(@"C:\$RECYCLE.BIN")]
    public void What_is_already_in_the_bin_is_refused(string path)
    {
        Assert.EndsWith("ligger allerede i papirkurven.", Refusal(path), StringComparison.Ordinal);
    }

    /// <summary>The path says C:, and the file is on another drive with another bin or none at all.</summary>
    [Fact]
    public void A_folder_linked_to_another_drive_is_noticed()
    {
        var links = new Dictionary<string, string>
        {
            [@"C:\hjem\link"] = @"C:\andet",
            [@"C:\hjem\ude"] = @"\\server\deling",
            [@"C:\hjem\omvej"] = @"C:\hjem\ude\under",
            [@"C:\hjem\ring"] = @"C:\hjem\ring",
        };

        Assert.False(Leaves(@"C:\hjem\a.txt"));
        Assert.False(Leaves(@"C:\hjem\link\a.txt"));
        Assert.True(Leaves(@"C:\hjem\ude\dyb\a.txt"));
        Assert.True(Leaves(@"C:\hjem\omvej\a.txt"));
        Assert.True(Leaves(@"C:\hjem\ring\a.txt"));

        // The link itself lies on C:, and it is the link that is recycled.
        Assert.False(Leaves(@"C:\hjem\ude"));

        bool Leaves(string path) => RecycleBinInfo.LeavesItsDrive(path, folder => links.GetValueOrDefault(folder));
    }

    [Fact]
    public void An_unknown_server_counts_as_a_network_drive()
    {
        Assert.Equal(DriveType.Network, RecycleBinInfo.For(@"\\findes-ikke.invalid\deling\a.txt").Type);
    }

    private string? Refusal(string path) => new RecycleGuard(_ => _bin, CloudFiles.IsOnlineOnly).Refusal(path);
}
