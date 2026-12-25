using System.IO;

namespace Stifinder.Preview.Files;

internal static class CloudFiles
{
    // FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS, FILE_ATTRIBUTE_RECALL_ON_OPEN and FILE_ATTRIBUTE_OFFLINE.
    private const int Recall = 0x400000 | 0x40000 | 0x1000;

    /// <summary>True when opening the file, or listing the folder, would make OneDrive fetch it from the network.</summary>
    public static bool IsCloudOnly(FileAttributes attributes) => ((int)attributes & Recall) != 0;
}

internal sealed class CloudOnlyException : IOException
{
    public CloudOnlyException()
        : base("Filen ligger kun i OneDrive.")
    {
    }

    public CloudOnlyException(string message)
        : base(message)
    {
    }

    public CloudOnlyException(string message, Exception inner)
        : base(message, inner)
    {
    }
}
