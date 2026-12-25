using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Stifinder.App.Platform;

/// <summary>
/// Asks the shell for icons on one background thread. Files of the same type share an icon, so a folder with
/// thousands of files only costs a handful of questions.
/// </summary>
/// <param name="filesExist">False in the demo: the icon is then found from the name alone.</param>
internal sealed partial class FileIcons(bool filesExist) : IFileIcons, IDisposable
{
    private const int MostOwnIcons = 1500;
    private const FileAttributes OnlyInCloud = (FileAttributes)0x00400000 | (FileAttributes)0x00040000 | FileAttributes.Offline;

    // These files carry an icon of their own. A shortcut is looked at first: see ShortcutIcon.
    private static readonly HashSet<string> OwnIcon = new([".exe", ".ico", ".lnk", ".cur", ".ani", ".url"], StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, ImageSource> _known = new(StringComparer.OrdinalIgnoreCase);

    // The newest question first: when the user scrolls, the rows on screen matter, not the ones that passed by.
    private readonly BlockingCollection<Question> _questions = new(new ConcurrentStack<Question>());
    private Thread? _thread;

    public ImageSource? TryGet(IconRequest request) => _known.GetValueOrDefault(KeyFor(request));

    public void Find(IconRequest request, Func<bool> isWanted, Action<ImageSource> done)
    {
        if (_questions.IsAddingCompleted)
        {
            return;
        }

        _questions.Add(new(request, isWanted, done));
        if (_thread is null)
        {
            _thread = new Thread(Work) { IsBackground = true, Name = "Ikoner", Priority = ThreadPriority.BelowNormal };
            _thread.SetApartmentState(ApartmentState.STA);
            _thread.Start();
        }
    }

    public void Dispose()
    {
        // The thread is a background thread and ends by itself when the queue is closed.
        _questions.CompleteAdding();
        _thread?.Join(TimeSpan.FromSeconds(1));
        _questions.Dispose();
    }

    private void Work()
    {
        foreach (var question in _questions.GetConsumingEnumerable())
        {
            if (!question.IsWanted())
            {
                continue;
            }

            try
            {
                var key = KeyFor(question.Request);
                if (!_known.TryGetValue(key, out var icon) && Load(question.Request) is { } loaded)
                {
                    if (_known.Count > MostOwnIcons)
                    {
                        _known.Clear();
                    }

                    _known[key] = icon = loaded;
                }

                if (icon is not null)
                {
                    question.Done(icon);
                }
            }
            catch (Exception e) when (e is ExternalException or ArgumentException or IOException or UnauthorizedAccessException)
            {
                Log.Error("Ikon", e);
            }
        }
    }

    private string KeyFor(IconRequest request)
    {
        var size = ListFor(request.Pixels);
        if (HasOwnIcon(request))
        {
            return $"{size}|{request.Path}";
        }

        return request.Subject == IconSubject.Folder ? $"{size}|mappe" : $"{size}|{Path.GetExtension(request.Path)}";
    }

    private bool HasOwnIcon(IconRequest request) =>
        request.Subject == IconSubject.Program
        || (filesExist && request.Subject == IconSubject.File && OwnIcon.Contains(Path.GetExtension(request.Path)));

    private BitmapSource? Load(IconRequest request)
    {
        // Reading the icon out of a file that is only in OneDrive's cloud would download it.
        var useFile = HasOwnIcon(request) && File.Exists(request.Path) && (File.GetAttributes(request.Path) & OnlyInCloud) == 0 &&
            ShortcutIcon.MayAskWindows(request.Path);
        var attributes = request.Subject == IconSubject.Folder ? FileAttributeDirectory : FileAttributeNormal;
        var info = default(ShellFileInfo);
        unsafe
        {
            var name = useFile ? request.Path : request.Subject == IconSubject.Folder ? "mappe" : "fil" + Path.GetExtension(request.Path);
            if (SHGetFileInfoW(name, attributes, &info, (uint)sizeof(ShellFileInfo), GetSystemIconIndex | (useFile ? 0 : UseFileAttributes)) == 0)
            {
                return null;
            }
        }

        var listId = new Guid("46EB5926-582E-4017-9FDF-E8998DAA0950");
        if (SHGetImageList(ListFor(request.Pixels), listId, out var list) != 0)
        {
            return null;
        }

        var handle = ImageList_GetIcon(list, info.IconIndex, Transparent);
        if (handle == 0)
        {
            return null;
        }

        try
        {
            var image = Imaging.CreateBitmapSourceFromHIcon(handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            image.Freeze();
            return image;
        }
        finally
        {
            DestroyIcon(handle);
        }
    }

    private static int ListFor(int pixels) => pixels switch
    {
        <= 16 => 1, // small, 16
        <= 32 => 0, // large, 32
        <= 48 => 2, // extra large, 48
        _ => 4, // jumbo, 256
    };

    private sealed record Question(IconRequest Request, Func<bool> IsWanted, Action<ImageSource> Done);

    private const uint FileAttributeDirectory = 0x10;
    private const uint FileAttributeNormal = 0x80;
    private const uint GetSystemIconIndex = 0x4000;
    private const uint UseFileAttributes = 0x10;
    private const uint Transparent = 1;

    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct ShellFileInfo
    {
        public nint Icon;
        public int IconIndex;
        public uint Attributes;
        public fixed char DisplayName[260];
        public fixed char TypeName[80];
    }

    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static unsafe partial nint SHGetFileInfoW(string path, uint attributes, ShellFileInfo* info, uint size, uint flags);

    [LibraryImport("shell32.dll")]
    private static partial int SHGetImageList(int list, in Guid id, out nint result);

    [LibraryImport("comctl32.dll")]
    private static partial nint ImageList_GetIcon(nint list, int index, uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyIcon(nint icon);
}
