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
/// <param name="load">Gets one icon, or null when there is none to have right now.</param>
internal sealed partial class FileIcons(bool filesExist, Func<IconRequest, ImageSource?> load) : IFileIcons, IDisposable
{
    private const int MostOwnIcons = 1500;
    private const int MostAttempts = 4;
    private const FileAttributes OnlyInCloud = (FileAttributes)0x00400000 | (FileAttributes)0x00040000 | FileAttributes.Offline;

    // These files carry an icon of their own. A shortcut is looked at first: see ShortcutIcon.
    private static readonly HashSet<string> OwnIcon = new([".exe", ".ico", ".lnk", ".cur", ".ani", ".url"], StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, ImageSource> _known = new(StringComparer.OrdinalIgnoreCase);

    // The newest question first: when the user scrolls, the rows on screen matter, not the ones that passed by.
    private readonly BlockingCollection<Question> _questions = new(new ConcurrentStack<Question>());
    private Thread? _thread;
    private int _unanswered;

    /// <summary>True when nobody is waiting for an icon.</summary>
    public bool IsIdle => Volatile.Read(ref _unanswered) == 0;

    public FileIcons(bool filesExist)
        : this(filesExist, request => Load(request, filesExist))
    {
    }

    public ImageSource? TryGet(IconRequest request) => _known.GetValueOrDefault(KeyFor(request));

    public void Find(IconRequest request, Func<bool> isWanted, Action<ImageSource> done)
    {
        if (!Ask(new(request, isWanted, done, 1)))
        {
            return;
        }

        if (_thread is null)
        {
            // Normal priority: a lower one gets no time at all while the index is being built, and the icons stay away for seconds.
            _thread = new Thread(Work) { IsBackground = true, Name = "Ikoner" };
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

    private bool Ask(Question question)
    {
        try
        {
            Interlocked.Increment(ref _unanswered);
            _questions.Add(question);
            return true;
        }
        catch (InvalidOperationException)
        {
            // The program is closing.
            Interlocked.Decrement(ref _unanswered);
            return false;
        }
    }

    private void Work()
    {
        foreach (var question in _questions.GetConsumingEnumerable())
        {
            if (question.IsWanted())
            {
                if (Answer(question.Request) is { } icon)
                {
                    question.Done(icon);
                }
                else if (question.Attempt < MostAttempts)
                {
                    _ = AskAgainAsync(question);
                }
            }

            Interlocked.Decrement(ref _unanswered);
        }
    }

    private ImageSource? Answer(IconRequest request)
    {
        var key = KeyFor(request);
        if (_known.TryGetValue(key, out var known))
        {
            return known;
        }

        try
        {
            if (load(request) is not { } loaded)
            {
                return null;
            }

            if (_known.Count > MostOwnIcons)
            {
                _known.Clear();
            }

            return _known[key] = loaded;
        }
        catch (Exception e) when (e is ExternalException or ArgumentException or IOException or UnauthorizedAccessException)
        {
            Log.Error("Ikon", e);
            return null;
        }
    }

    /// <summary>The shell sometimes has no icon to give while it is busy, for example just after signing in.</summary>
    private async Task AskAgainAsync(Question question)
    {
        await Task.Delay(TimeSpan.FromMilliseconds(300 * question.Attempt)).ConfigureAwait(false);
        Ask(question with { Attempt = question.Attempt + 1 });
    }

    private string KeyFor(IconRequest request)
    {
        var size = ListFor(request.Pixels);
        if (HasOwnIcon(request, filesExist))
        {
            return $"{size}|{request.Path}";
        }

        return request.Subject == IconSubject.Folder ? $"{size}|mappe" : $"{size}|{Path.GetExtension(request.Path)}";
    }

    private static bool HasOwnIcon(IconRequest request, bool filesExist) =>
        request.Subject == IconSubject.Program
        || (filesExist && request.Subject == IconSubject.File && OwnIcon.Contains(Path.GetExtension(request.Path)));

    private static BitmapSource? Load(IconRequest request, bool filesExist)
    {
        // Reading the icon out of a file that is only in OneDrive's cloud would download it.
        var useFile = HasOwnIcon(request, filesExist) && File.Exists(request.Path) && (File.GetAttributes(request.Path) & OnlyInCloud) == 0 &&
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

    private sealed record Question(IconRequest Request, Func<bool> IsWanted, Action<ImageSource> Done, int Attempt);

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
