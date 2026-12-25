namespace Stifinder.Core.Model;

public enum FileKind
{
    Folder,
    Pdf,
    Document,
    Spreadsheet,
    Presentation,
    Text,
    Code,
    Image,
    Video,
    Audio,
    Archive,
    Installer,
    Other,
}

/// <summary>How far the indexer has come with the text inside a file.</summary>
public enum ContentState
{
    /// <summary>The kind of file has no text we read, or it is a folder.</summary>
    NotApplicable,
    Pending,
    Indexed,

    /// <summary>OneDrive has the file in the cloud only. Reading it would download it, so only the name is searchable.</summary>
    CloudOnly,
    TooLarge,
    Failed,
}

/// <summary>One file or folder in the index. <see cref="Extension"/> is lower case without the dot.</summary>
public sealed record FileEntry(
    long Id,
    string Path,
    string Name,
    string Directory,
    string Extension,
    FileKind Kind,
    long Size,
    DateTime ModifiedUtc,
    DateTime CreatedUtc,
    ContentState Content)
{
    public bool IsFolder => Kind == FileKind.Folder;
}
