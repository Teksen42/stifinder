namespace Stifinder.Core.Windows;

internal static class CloudFiles
{
    // FILE_ATTRIBUTE_RECALL_ON_OPEN and FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS, which .NET has no names for.
    private const FileAttributes Recall = (FileAttributes)0x00440000;

    /// <summary>OneDrive shows the name, but the content is not on the computer.</summary>
    public static bool IsOnlineOnly(FileAttributes attributes) => (attributes & Recall) != 0;
}
