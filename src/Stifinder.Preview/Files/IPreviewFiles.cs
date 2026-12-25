using System.IO;

namespace Stifinder.Preview.Files;

/// <summary>The only way the preview touches the disk, so a test can show that a cloud-only file is never opened.</summary>
internal interface IPreviewFiles
{
    /// <summary>The facts of a file or folder, or null when it is not there. Never opens it.</summary>
    PreviewItem? Look(string path);

    /// <summary>
    /// Opens for reading while others may write, rename and delete. The caller lets go of it again.
    /// Throws <see cref="CloudOnlyException"/> for a file that is not on this computer.
    /// </summary>
    Stream OpenRead(string path);
}
