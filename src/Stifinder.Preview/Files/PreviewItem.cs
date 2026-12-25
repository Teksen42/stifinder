using Stifinder.Core.Model;

namespace Stifinder.Preview.Files;

/// <summary>What Windows knows about a file or folder without opening it. Times are local.</summary>
internal sealed record PreviewItem(
    string Path,
    string Name,
    string Directory,
    string Extension,
    FileKind Kind,
    long Size,
    DateTime Modified,
    DateTime Created,
    bool IsCloudOnly)
{
    public bool IsFolder => Kind == FileKind.Folder;
}
