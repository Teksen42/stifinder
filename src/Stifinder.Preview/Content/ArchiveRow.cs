using System.Windows.Media.Imaging;
using Stifinder.Preview.Files;
using Stifinder.Preview.Readers;

namespace Stifinder.Preview.Content;

/// <summary>One line in the list of a zip file. Public getters, because the window binds to them.</summary>
internal sealed class ArchiveRow(ZipItem item)
{
    private readonly int _slash = LastSlash(item.Name);

    public string FullName => ForScreen.Name(item.Name);

    public string Name => ForScreen.Name(item.Name[(_slash + 1)..].TrimEnd('/', '\\'));

    public string Folder => _slash > 0 ? "   " + ForScreen.Name(item.Name[.._slash]) : "";

    public string Size => item.IsFolder ? "" : DanishText.Size(Math.Max(0, item.Size));

    /// <summary>Asked for when the row comes on screen, so a long list does not ask for them all.</summary>
    public BitmapSource? Icon => WindowsIcon.For(item.IsFolder ? "" : ExtensionOf(item.Name), item.IsFolder);

    public static string ExtensionOf(string name)
    {
        var last = name[(LastSlash(name) + 1)..];
        var dot = last.LastIndexOf('.');
        return dot < 0 ? "" : last[(dot + 1)..].ToLowerInvariant();
    }

    private static int LastSlash(string name) => name.AsSpan().TrimEnd("/\\").LastIndexOfAny('/', '\\');
}
