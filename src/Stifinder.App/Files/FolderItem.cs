using Stifinder.Core.Model;
using static Stifinder.Core.Text.Speech;

namespace Stifinder.App.Files;

/// <summary>One line in a folder.</summary>
internal sealed record FolderItem(
    string Path,
    string Name,
    bool IsFolder,
    long Size,
    DateTime ModifiedUtc,
    bool IsHidden = false,
    bool IsCloudOnly = false)
{
    public FileKind Kind => IsFolder ? FileKind.Folder : FileKinds.FromExtension(System.IO.Path.GetExtension(Name));

    public string TypeText
    {
        get
        {
            var kind = Kind;
            var extension = System.IO.Path.GetExtension(Name).TrimStart('.');
            return kind == FileKind.Other && extension.Length is > 0 and <= 8
                ? extension.ToUpperInvariant() + Say("-fil", " file")
                : FileKinds.NameOf(kind);
        }
    }
}
