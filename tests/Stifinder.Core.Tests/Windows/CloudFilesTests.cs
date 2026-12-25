using Stifinder.Core.Windows;

namespace Stifinder.Core.Tests.Windows;

public sealed class CloudFilesTests
{
    [Theory]
    [InlineData(0x400000, true)] // recall on data access
    [InlineData(0x40000, true)] // recall on open
    [InlineData(0x1000, true)] // offline
    [InlineData(0x80 | 0x400000, true)]
    [InlineData(0x400 | 0x400000, true)] // as OneDrive does it, with a reparse point
    [InlineData(0x400 | 0x20, false)] // a reparse point, but the file is here
    [InlineData(0x80, false)]
    [InlineData(0x80000, false)] // pinned: always kept on this computer
    [InlineData(0x100000, false)] // unpinned, but still here
    public void Reads_the_marks_of_onedrive(int attributes, bool cloudOnly)
    {
        Assert.Equal(cloudOnly, CloudFiles.IsCloudOnly((FileAttributes)attributes));
    }
}
