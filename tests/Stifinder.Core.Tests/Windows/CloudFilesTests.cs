using Stifinder.Core.Windows;

namespace Stifinder.Core.Tests.Windows;

public sealed class CloudFilesTests
{
    [Theory]
    [InlineData(0x400000, true, true)] // recall on data access
    [InlineData(0x40000, true, true)] // recall on open
    [InlineData(0x1000, true, false)] // offline
    [InlineData(0x80 | 0x400000, true, true)]
    [InlineData(0x400 | 0x400000, true, true)] // as OneDrive does it, with a reparse point
    [InlineData(0x400 | 0x20, false, false)] // a reparse point, but the file is here
    [InlineData(0x80, false, false)]
    [InlineData(0x80000, false, false)] // pinned: always kept on this computer
    [InlineData(0x100000, false, false)] // unpinned, but still here
    public void Reads_the_marks_of_onedrive(int attributes, bool cloudOnly, bool onlineOnly)
    {
        Assert.Equal(cloudOnly, CloudFiles.IsCloudOnly((FileAttributes)attributes));
        Assert.Equal(onlineOnly, CloudFiles.IsOnlineOnly((FileAttributes)attributes));
    }
}
