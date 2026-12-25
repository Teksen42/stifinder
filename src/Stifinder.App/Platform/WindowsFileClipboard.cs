using System.Collections.Specialized;
using System.Windows;
using Stifinder.App.Files;

namespace Stifinder.App.Platform;

/// <summary>
/// The normal Windows clipboard. The list of files says what, and "Preferred DropEffect" says whether they were cut
/// or copied, so files can go both ways between this window and Windows' own Explorer.
/// </summary>
internal sealed class WindowsFileClipboard : IFileClipboard
{
    public void Set(IReadOnlyList<string> paths, bool cut) => Clipboard.SetDataObject(FileData.Create(paths, cut), copy: true);

    public ClipboardFiles? Get()
    {
        if (!Clipboard.ContainsFileDropList())
        {
            return null;
        }

        var paths = Clipboard.GetFileDropList().Cast<string>().Where(path => !string.IsNullOrEmpty(path)).ToList();
        return paths.Count == 0 ? null : new(paths, FileData.IsCut(Clipboard.GetDataObject()));
    }

    public void SetText(string text) => Clipboard.SetDataObject(text, copy: true);

    public void Clear() => Clipboard.Clear();
}

internal static class FileData
{
    private const string PreferredDropEffect = "Preferred DropEffect";

    public static DataObject Create(IReadOnlyList<string> paths, bool cut)
    {
        var list = new StringCollection();
        list.AddRange([.. paths]);
        var data = new DataObject();
        data.SetFileDropList(list);
        data.SetData(PreferredDropEffect, new MemoryStream(BitConverter.GetBytes((int)(cut ? DragDropEffects.Move : DragDropEffects.Copy | DragDropEffects.Link))));
        return data;
    }

    public static bool IsCut(IDataObject? data)
    {
        if (data?.GetData(PreferredDropEffect) is not MemoryStream stream)
        {
            return false;
        }

        // Explorer writes four bytes. Move is on its own when the files were cut.
        var bytes = new byte[4];
        stream.Position = 0;
        return stream.Read(bytes, 0, 4) == 4 && ((DragDropEffects)BitConverter.ToInt32(bytes) & (DragDropEffects.Move | DragDropEffects.Copy)) == DragDropEffects.Move;
    }

    public static IReadOnlyList<string> Paths(IDataObject data) =>
        data.GetDataPresent(DataFormats.FileDrop) && data.GetData(DataFormats.FileDrop) is string[] paths ? paths : [];
}
