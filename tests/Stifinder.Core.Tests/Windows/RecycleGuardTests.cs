using Stifinder.Core.Windows;

namespace Stifinder.Core.Tests.Windows;

public sealed class RecycleGuardTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private RecycleBinInfo _bin = new(DriveType.Fixed, IsDisabled: false, MaxBytes: long.MaxValue, Root: @"C:\");
    private long _used;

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

    /// <summary>The bin throws the oldest out when it is full, and that would be the first of the things just put there.</summary>
    [Fact]
    public void Things_that_only_fit_one_at_a_time_are_refused_together()
    {
        _bin = _bin with { MaxBytes = 10 };
        var paths = new[] { _temp.Write("a.txt", "123456"), _temp.Write("b.txt", "123456") };

        Assert.Null(Refusal(paths[0]));
        Assert.Null(Refusal(paths[1]));
        Assert.Equal(
            "Tingene fylder 12 byte tilsammen, og papirkurven kan kun rumme 10 byte, så de første ville blive slettet for altid. Intet er rørt. Tag færre ad gangen, og tøm papirkurven ind imellem.",
            Guard().Refusal(paths));
    }

    [Fact]
    public void Each_drive_has_its_own_bin()
    {
        var a = _temp.Write("a.txt", "123456");
        var b = _temp.Write("b.txt", "123456");
        var guard = new RecycleGuard(path => new(DriveType.Fixed, false, 10, path == a ? @"C:\" : @"D:\"), CloudFiles.IsCloudOnly, _ => 0);

        Assert.Null(guard.Refusal([a, b]));
    }

    /// <summary>What lies in the bin already was put there because it can be fetched again.</summary>
    [Fact]
    public void A_bin_that_would_throw_something_out_is_refused()
    {
        _bin = _bin with { MaxBytes = 5L << 30 };
        _used = (5L << 30) - 3;

        Assert.Null(Refusal(_temp.Write("lille.txt", "123")));
        Assert.Equal(
            "Papirkurven er for fuld. Der er plads til 3 byte mere, og \"a.txt\" fylder 4 byte, så Windows ville slette noget af det, der ligger i den, for altid. Intet er rørt. Tøm papirkurven, og prøv igen.",
            Refusal(_temp.Write("a.txt", "1234")));
    }

    /// <summary>The tidying recycles one file at a time, and asking Windows each time would be slow.</summary>
    [Fact]
    public void One_at_a_time_counts_together_without_asking_every_time()
    {
        _bin = _bin with { MaxBytes = 10 };
        var asked = 0;
        var clock = new ManualClock();
        var guard = new RecycleGuard(_ => _bin, CloudFiles.IsCloudOnly, _ => { asked++; return 0; }, clock);
        var file = _temp.Write("a.txt", "1234");

        Assert.Null(guard.Refusal([file]));
        Assert.Null(guard.Refusal([file]));
        Assert.NotNull(guard.Refusal([file]));
        Assert.Equal(1, asked);

        clock.Now += TimeSpan.FromMinutes(1);
        Assert.Null(guard.Refusal([file]));
        Assert.Equal(2, asked);
    }

    [Fact]
    public void Windows_tells_how_much_is_in_the_bin()
    {
        Assert.InRange(RecycleBinInfo.UsedBytes(Path.GetPathRoot(_temp.Path)!), 0, new DriveInfo(Path.GetPathRoot(_temp.Path)!).TotalSize);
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
        var guard = new RecycleGuard(_ => _bin, attributes => true, _ => 0);

        Assert.Equal("\"sky.txt\" ligger kun i OneDrive og ikke på computeren, så den kan ikke komme i papirkurven. Den er ikke rørt.", guard.Refusal([online]));
        Assert.Equal("\"mappe\" har filer, der kun ligger i OneDrive og ikke på computeren, så den kan ikke komme i papirkurven. Den er ikke rørt.", guard.Refusal([_temp.Combine("mappe")]));
    }

    /// <summary>The mark every other place counts as well. Windows deletes such a file without the Recycle Bin.</summary>
    [Fact]
    public void A_file_that_is_only_marked_as_offline_is_refused_too()
    {
        var path = _temp.Write("sky.txt");
        File.SetAttributes(path, FileAttributes.Offline);

        Assert.Contains("ligger kun i OneDrive", new RecycleGuard().Refusal([path]), StringComparison.Ordinal);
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

    private string? Refusal(string path) => Guard().Refusal([path]);

    private RecycleGuard Guard() => new(_ => _bin, CloudFiles.IsCloudOnly, _ => _used);

    private sealed class ManualClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.UnixEpoch;

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
