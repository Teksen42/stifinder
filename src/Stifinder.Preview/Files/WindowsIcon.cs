using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Stifinder.Preview.Files;

/// <summary>
/// The large icon Windows shows for a kind of file. It is asked for by extension and not by path, so no file
/// is opened, no cloud file is fetched, and no program gets to pose with an icon of its own.
/// </summary>
internal static unsafe partial class WindowsIcon
{
    private const uint UseAttributes = 0x10;
    private const uint SystemIconIndex = 0x4000;
    private const int Jumbo = 4;
    private const int ExtraLarge = 2;

    private static readonly ConcurrentDictionary<(string, bool), BitmapSource> Known = new();
    private static readonly Lock OneAtATime = new();

    /// <summary>Can be called from any thread, and may take a moment the first time. Null only when Windows has no answer.</summary>
    public static BitmapSource? For(string extension, bool isFolder)
    {
        if (IfKnown(extension, isFolder) is { } known)
        {
            return known;
        }

        // Windows answers with nothing now and then when several threads ask at once.
        lock (OneAtATime)
        {
            if (IfKnown(extension, isFolder) is { } justFound)
            {
                return justFound;
            }

            // Only a found icon is remembered, so one bad moment does not leave the kind without an icon.
            var key = KeyOf(extension, isFolder);
            return Load(key.Extension, isFolder) is { } icon ? Known[key] = icon : null;
        }
    }

    /// <summary>The icon if it has been found before. Never waits.</summary>
    public static BitmapSource? IfKnown(string extension, bool isFolder) => Known.GetValueOrDefault(KeyOf(extension, isFolder));

    private static (string Extension, bool IsFolder) KeyOf(string extension, bool isFolder) => (extension.Length > 20 ? "" : extension, isFolder);

    private static BitmapSource? Load(string extension, bool isFolder)
    {
        FileInfoResult result = default;
        var name = isFolder ? "mappe" : "fil" + (extension.Length > 0 ? "." + extension : "");
        var attributes = isFolder ? FileAttributes.Directory : FileAttributes.Normal;
        fixed (char* path = name)
        {
            if (SHGetFileInfo(path, (uint)attributes, &result, (uint)sizeof(FileInfoResult), UseAttributes | SystemIconIndex) == 0)
            {
                return null;
            }
        }

        // Old icons have no large version, and Windows then puts the small one in the corner of an empty square.
        return FromList(Jumbo, result.IconIndex) is { } jumbo && !IsOnlyInCorner(jumbo) ? jumbo : FromList(ExtraLarge, result.IconIndex);
    }

    private static BitmapSource? FromList(int size, int index)
    {
        var id = new Guid("46EB5926-582E-4017-9FDF-E8998DAA0950");
        nint list = 0;
        if (SHGetImageList(size, &id, &list) < 0 || list == 0)
        {
            return null;
        }

        nint icon = 0;
        try
        {
            // IImageList::GetIcon is the eighth method after the three of IUnknown.
            var getIcon = (delegate* unmanaged[Stdcall]<nint, int, uint, nint*, int>)(*(void***)list)[10];
            const uint transparent = 1;
            if (getIcon(list, index, transparent, &icon) < 0 || icon == 0)
            {
                return null;
            }

            var picture = Imaging.CreateBitmapSourceFromHIcon(icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            picture.Freeze();
            return picture;
        }
        catch (Exception e) when (e is COMException or ArgumentException or OutOfMemoryException)
        {
            return null;
        }
        finally
        {
            if (icon != 0)
            {
                DestroyIcon(icon);
            }

            Marshal.Release(list);
        }
    }

    private static bool IsOnlyInCorner(BitmapSource picture)
    {
        var bgra = new FormatConvertedBitmap(picture, PixelFormats.Bgra32, null, 0);
        var stride = bgra.PixelWidth * 4;
        var pixels = new byte[stride * bgra.PixelHeight];
        bgra.CopyPixels(pixels, stride, 0);
        for (var y = 0; y < bgra.PixelHeight; y++)
        {
            for (var x = y < 50 ? 50 : 0; x < bgra.PixelWidth; x++)
            {
                if (pixels[(y * stride) + (x * 4) + 3] != 0)
                {
                    return false;
                }
            }
        }

        return true;
    }

    [LibraryImport("shell32.dll", EntryPoint = "SHGetFileInfoW")]
    private static partial nint SHGetFileInfo(char* path, uint attributes, FileInfoResult* result, uint size, uint flags);

    [LibraryImport("shell32.dll")]
    private static partial int SHGetImageList(int size, Guid* id, nint* list);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyIcon(nint icon);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct FileInfoResult
    {
        public nint Icon;
        public int IconIndex;
        public uint Attributes;
        public fixed char DisplayName[260];
        public fixed char TypeName[80];
    }
}
