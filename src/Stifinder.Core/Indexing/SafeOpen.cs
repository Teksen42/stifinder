using Microsoft.Win32.SafeHandles;

namespace Stifinder.Core.Indexing;

/// <summary>A file OneDrive only has in the cloud. Opening it would download it, so it is never opened.</summary>
internal static class CloudFiles
{
    // Not in FileAttributes. See FILE_ATTRIBUTE_RECALL_ON_* in winnt.h.
    private const FileAttributes RecallOnOpen = (FileAttributes)0x40000;
    private const FileAttributes RecallOnDataAccess = (FileAttributes)0x400000;

    public static bool IsCloudOnly(FileAttributes attributes) =>
        (attributes & (RecallOnOpen | RecallOnDataAccess | FileAttributes.Offline)) != 0;
}

/// <summary>Thrown instead of opening a file that is only in the cloud.</summary>
internal sealed class CloudOnlyException : IOException;

/// <summary>The only way this part of the program opens the user's files.</summary>
internal static class SafeOpen
{
    /// <summary>
    /// Opens for reading without getting in the way of other programs. The attributes are checked before the file is
    /// opened and again on the open file, and Windows is told not to fetch anything from the cloud.
    /// </summary>
    public static FileStream Read(string path)
    {
        if (CloudFiles.IsCloudOnly(File.GetAttributes(path)))
        {
            throw new CloudOnlyException();
        }

        var handle = NativeFiles.OpenWithoutRecall(path);
        try
        {
            return CloudFiles.IsCloudOnly(File.GetAttributes(handle)) ? throw new CloudOnlyException() : Wrap(handle);
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    private static FileStream Wrap(SafeFileHandle handle) => new(handle, FileAccess.Read, bufferSize: 64 * 1024);
}
