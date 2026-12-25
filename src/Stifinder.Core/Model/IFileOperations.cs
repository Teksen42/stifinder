namespace Stifinder.Core.Model;

/// <summary>Changes to the file system. Nothing here deletes permanently.</summary>
public interface IFileOperations
{
    /// <summary>Moves one file or folder. Throws when the destination exists; never overwrites.</summary>
    void Move(string source, string destination);

    /// <summary>Sends to the Recycle Bin. Throws, and leaves the file alone, when it cannot be recycled.</summary>
    void Recycle(string path);
}
