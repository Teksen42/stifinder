using System.Runtime.InteropServices;
using static Stifinder.Core.Text.Speech;

namespace Stifinder.Core.Settings;

public sealed record KnownFolder(string Name, string Path);

/// <summary>The user's own folders. OneDrive may have moved them, so Windows is asked where they are.</summary>
public static partial class KnownFolders
{
    private static readonly Guid DownloadsId = new("374DE290-123F-4565-9164-39C4925E467B");

    public static string Downloads => Ask(DownloadsId) ?? Path.Combine(UserProfile, "Downloads");

    public static string Desktop => Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);

    public static string Documents => Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

    public static string Pictures => Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);

    public static string UserProfile => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    public static IReadOnlyList<KnownFolder> All()
    {
        var folders = new List<KnownFolder>
        {
            new(Say("Skrivebord", "Desktop"), Desktop),
            new(Say("Overførsler", "Downloads"), Downloads),
            new(Say("Dokumenter", "Documents"), Documents),
            new(Say("Billeder", "Pictures"), Pictures),
        };
        var oneDrive = Environment.GetEnvironmentVariable("OneDrive");
        if (!string.IsNullOrEmpty(oneDrive))
        {
            folders.Add(new("OneDrive", oneDrive));
        }

        return [.. folders.Where(folder => folder.Path.Length > 0)];
    }

    private static string? Ask(Guid id)
    {
        var pointer = IntPtr.Zero;
        try
        {
            return SHGetKnownFolderPath(id, 0, IntPtr.Zero, out pointer) == 0 ? Marshal.PtrToStringUni(pointer) : null;
        }
        finally
        {
            Marshal.FreeCoTaskMem(pointer);
        }
    }

    [LibraryImport("shell32.dll")]
    private static partial int SHGetKnownFolderPath(in Guid id, uint flags, IntPtr token, out IntPtr path);
}
