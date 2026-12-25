using Stifinder.Core.Model;

namespace Stifinder.Core.Tidy;

/// <summary>
/// A file directly in the folder. <paramref name="IsWhole"/> is false for shortcuts and downloads that are not done,
/// <paramref name="CanMove"/> for everything that must stay where it is.
/// </summary>
internal sealed record LooseFile(string Path, string Name, FileKind Kind, long Size, DateTime ModifiedUtc, bool CloudOnly, bool IsWhole, bool CanMove)
{
    /// <summary>Stays because it was changed within the last day: it may still be in use.</summary>
    public bool IsNew { get; init; }

    /// <summary>The day the user sees in the window.</summary>
    public DateOnly Modified => DateOnly.FromDateTime(ModifiedUtc.ToLocalTime());
}

/// <summary>What lies in the folder. <paramref name="IsEmpty"/> looks away from the files Windows hides.</summary>
internal sealed record FolderContent(IReadOnlyList<LooseFile> Files, IReadOnlyList<string> Targets, IReadOnlySet<string> Taken, bool IsEmpty);

internal static class LooseFiles
{
    /// <summary>OneDrive marks a file that is only in the cloud with one or more of these: recall on open, recall on read and offline.</summary>
    private const FileAttributes CloudOnly = (FileAttributes)(0x40000 | 0x400000 | 0x1000);

    private static readonly EnumerationOptions Everything = new() { AttributesToSkip = 0, IgnoreInaccessible = true };

    private static readonly HashSet<string> ExtensionsThatStay = new(StringComparer.OrdinalIgnoreCase)
    {
        ".lnk", ".url", ".website", ".appref-ms", // shortcuts
        ".crdownload", ".part", ".partial", ".download", ".opdownload", ".tmp", ".temp", // downloads that are not done
    };

    public static bool IsCloudOnly(FileAttributes attributes) => (attributes & CloudOnly) != 0;

    /// <summary>Looks at names and attributes only. No file is opened for reading.</summary>
    public static FolderContent Read(string root, DateTime nowUtc, CancellationToken cancellationToken)
    {
        var folder = new DirectoryInfo(root);
        var files = new List<LooseFile>();
        var targets = new List<string>();
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var visible = 0;
        var realRoot = NativeFiles.RealPath(root);
        foreach (var entry in folder.EnumerateFileSystemInfos("*", Everything))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var hidden = (entry.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0;
            visible += hidden ? 0 : 1;
            if (entry is FileInfo file)
            {
                taken.Add(file.Name); // A folder cannot have the name of a file.
                if (!hidden)
                {
                    files.Add(Describe(file, nowUtc));
                }
            }
            else if (!hidden && !entry.Name.StartsWith('.') && FolderNames.IsUsable(entry.Name) && IsDirectlyIn(entry.FullName, realRoot) && !TidyGuard.IsWhole(entry.FullName))
            {
                targets.Add(entry.Name);
            }
            else
            {
                taken.Add(entry.Name);
            }
        }

        return new FolderContent(files, targets, taken, visible == 0);
    }

    /// <summary>False for a link that leads out of the folder.</summary>
    public static bool IsDirectlyIn(string path, string realRoot) =>
        Path.GetDirectoryName(NativeFiles.RealPath(path)) is { } parent && TidyGuard.IsSame(parent, realRoot);

    private static LooseFile Describe(FileInfo file, DateTime nowUtc)
    {
        var cloudOnly = IsCloudOnly(file.Attributes);
        var kind = FileKinds.FromExtension(file.Extension);
        var isWhole =
            !ExtensionsThatStay.Contains(file.Extension) &&
            !file.Name.StartsWith('.') &&
            !file.Name.StartsWith("~$", StringComparison.Ordinal) && // Office's own mark for an open document
            file.Name[^1] is not ('.' or ' ') && // Windows drops these, and could then take another file for this one.
            !FolderNames.HasBrokenCharacter(file.Name) &&
            file.LinkTarget is null;
        var age = nowUtc - file.LastWriteTimeUtc;
        var stays =
            !isWhole ||
            age < TimeSpan.FromDays(1) ||
            (!cloudOnly && !NativeFiles.CanBeMoved(file.FullName)); // A file that is not here cannot be open in a program.
        return new LooseFile(file.FullName, file.Name, kind, file.Length, file.LastWriteTimeUtc, cloudOnly, isWhole, !stays)
        {
            IsNew = isWhole && age >= TimeSpan.Zero && age < TimeSpan.FromDays(1),
        };
    }
}
