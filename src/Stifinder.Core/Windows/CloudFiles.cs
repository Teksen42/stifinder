namespace Stifinder.Core.Windows;

/// <summary>How OneDrive marks a file that is only in the cloud. Asking for the attributes does not download it.</summary>
public static class CloudFiles
{
    // FILE_ATTRIBUTE_RECALL_ON_OPEN and FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS, which .NET has no names for.
    private const FileAttributes Recall = (FileAttributes)(0x0004_0000 | 0x0040_0000);

    /// <summary>True when opening the file, or listing the folder, would fetch it from the network.</summary>
    public static bool IsCloudOnly(FileAttributes attributes) => (attributes & (Recall | FileAttributes.Offline)) != 0;
}
