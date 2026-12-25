using Stifinder.Core.Model;
using static Stifinder.Core.Text.Speech;

namespace Stifinder.Core.Windows;

/// <summary>
/// Changes to files. Nothing is overwritten without Windows asking the user, and nothing is deleted for good: what the
/// Recycle Bin cannot take is left alone with an explanation.
/// </summary>
public sealed class DesktopFiles : IDesktopFiles
{
    private readonly IFileOperationEngine _engine;
    private readonly Func<IReadOnlyList<string>, string?> _refusal;

    public DesktopFiles()
        : this(new ShellFileOperation(), new RecycleGuard().Refusal)
    {
    }

    /// <param name="refusal">Why the paths cannot be recycled together, or null when they can.</param>
    internal DesktopFiles(IFileOperationEngine engine, Func<IReadOnlyList<string>, string?> refusal)
    {
        _engine = engine;
        _refusal = refusal;
    }

    public void Move(string source, string destination)
    {
        var from = Existing(source);
        var to = Clean(destination);
        if (from.Equals(to, StringComparison.Ordinal))
        {
            return;
        }

        var isFolder = Directory.Exists(from);
        if (isFolder && IsBelow(to, from))
        {
            throw IntoItself(from, Say("flyttes", "moved"));
        }

        if (Path.GetDirectoryName(to) is { } parent && !Directory.Exists(parent))
        {
            throw FileErrors.MissingFolder(parent);
        }

        // Another drive means a copy, and that would fetch the file from OneDrive.
        var sameDrive = string.Equals(Path.GetPathRoot(from), Path.GetPathRoot(to), StringComparison.OrdinalIgnoreCase);
        if (!sameDrive && (isFolder || CloudFiles.IsCloudOnly(File.GetAttributes(from))))
        {
            throw new IOException(Say(
                $"\"{Path.GetFileName(from)}\" kan ikke flyttes til et andet drev på den måde. Kopiér den i stedet.",
                $"\"{Path.GetFileName(from)}\" cannot be moved to another drive that way. Copy it instead."));
        }

        ChangePath(from, to, isFolder);
    }

    public void Recycle(string path)
    {
        var full = Existing(path);
        ThrowIfRefused([full]);
        ThrowIfNotRecycled([full], _engine.Run(new(FileOperation.Recycle, [full], Silent: true)));
    }

    public void CopyInto(IReadOnlyList<string> paths, string targetFolder, IntPtr owner)
    {
        var (target, items) = Prepare(paths, targetFolder, Say("kopieres", "copied"));
        var here = items.Where(path => IsIn(path, target)).ToList();
        if (here.Count > 0)
        {
            _engine.Run(new(FileOperation.Copy, here, target, owner, KeepBoth: true));
        }

        var elsewhere = items.Except(here).ToList();
        if (elsewhere.Count > 0)
        {
            _engine.Run(new(FileOperation.Copy, elsewhere, target, owner));
        }
    }

    public void MoveInto(IReadOnlyList<string> paths, string targetFolder, IntPtr owner)
    {
        var (target, items) = Prepare(paths, targetFolder, Say("flyttes", "moved"));
        var elsewhere = items.Where(path => !IsIn(path, target)).ToList();
        if (elsewhere.Count > 0)
        {
            _engine.Run(new(FileOperation.Move, elsewhere, target, owner));
        }
    }

    public void RecycleAll(IReadOnlyList<string> paths, IntPtr owner)
    {
        var items = Distinct(paths);
        if (items.Count == 0)
        {
            return;
        }

        ThrowIfRefused(items);
        var result = _engine.Run(new(FileOperation.Recycle, items, Owner: owner));
        if (!result.Cancelled)
        {
            ThrowIfNotRecycled(items, result);
        }
    }

    public string Rename(string path, string newName)
    {
        var from = Existing(path);
        var parent = Path.GetDirectoryName(from) ?? throw new IOException(Say("Et drev kan ikke omdøbes her.", "A drive cannot be renamed here."));
        var to = Path.Combine(parent, FileNames.Check(newName));
        if (!from.Equals(to, StringComparison.Ordinal))
        {
            ChangePath(from, to, Directory.Exists(from));
        }

        return to;
    }

    public string CreateFolder(string parent, string? name = null)
    {
        var folder = Clean(parent);
        if (!Directory.Exists(folder))
        {
            throw FileErrors.MissingFolder(folder);
        }

        var clean = FileNames.Check(name ?? Say("Ny mappe", "New folder"));
        var path = Path.Combine(folder, clean);
        for (var number = 2; Path.Exists(path); number++)
        {
            path = Path.Combine(folder, $"{clean} ({number})");
        }

        try
        {
            Directory.CreateDirectory(path);
            return path;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw FileErrors.Explain(e, path);
        }
    }

    private static void ChangePath(string from, string to, bool isFolder)
    {
        // The same name in other letters is the same item, and not a name that is taken.
        if (Path.Exists(to) && !from.Equals(to, StringComparison.OrdinalIgnoreCase))
        {
            throw FileErrors.Taken(to);
        }

        try
        {
            // Neither of them overwrites, so a file that turned up since the check is safe too.
            if (isFolder)
            {
                Directory.Move(from, to);
            }
            else
            {
                File.Move(from, to);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw Path.Exists(from) && FileErrors.IsTaken(e) ? FileErrors.Taken(to) : FileErrors.Explain(e, from);
        }
    }

    private static (string Target, List<string> Items) Prepare(IReadOnlyList<string> paths, string targetFolder, string verb)
    {
        var target = Clean(targetFolder);
        if (!Directory.Exists(target))
        {
            throw FileErrors.MissingFolder(target);
        }

        var items = Distinct(paths);
        return items.FirstOrDefault(path => IsBelow(target, path) || target.Equals(path, StringComparison.OrdinalIgnoreCase)) is { } folder
            ? throw IntoItself(folder, verb)
            : (target, items);
    }

    private static List<string> Distinct(IReadOnlyList<string> paths) =>
        [.. paths.Select(Existing).Distinct(StringComparer.OrdinalIgnoreCase)];

    private void ThrowIfRefused(IReadOnlyList<string> paths)
    {
        if (_refusal(paths) is { } reason)
        {
            throw new IOException(reason);
        }
    }

    private static void ThrowIfNotRecycled(IEnumerable<string> paths, FileOperationResult result)
    {
        foreach (var path in paths.Except(result.Recycled, StringComparer.OrdinalIgnoreCase))
        {
            var name = Path.GetFileName(path);
            var isThere = Path.Exists(path);
            if (isThere && result.Reason is { } reason)
            {
                throw reason;
            }

            throw new IOException(isThere
                ? Say($"\"{name}\" kunne ikke lægges i papirkurven, så den er ikke rørt.", $"\"{name}\" could not be put in the Recycle Bin, so it has not been touched.")
                : Say(
                    $"\"{name}\" er væk, men Windows bekræftede ikke, at den ligger i papirkurven. Kig efter den der.",
                    $"\"{name}\" is gone, but Windows did not confirm that it is in the Recycle Bin. Look for it there."));
        }
    }

    private static string Existing(string path)
    {
        var full = Clean(path);
        return Path.Exists(full) ? full : throw FileErrors.Missing(full);
    }

    private static string Clean(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        // Windows drops a dot or a space at the end of a name without a word, so "brev.pdf." would become the file
        // "brev.pdf" beside it, and that one would be moved or recycled instead of the one the user chose.
        foreach (var name in path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
        {
            if (name.Length > 0 && name is not ("." or "..") && name[^1] is '.' or ' ')
            {
                throw new IOException(Say(
                    $"Windows kan ikke arbejde med navnet \"{name}\", fordi det slutter med et punktum eller et mellemrum. Intet er rørt.",
                    $"Windows cannot work with the name \"{name}\" because it ends with a dot or a space. Nothing has been touched."));
            }
        }

        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    }

    private static bool IsIn(string path, string folder) =>
        string.Equals(Path.GetDirectoryName(path), folder, StringComparison.OrdinalIgnoreCase);

    private static bool IsBelow(string path, string folder) =>
        path.StartsWith(Path.TrimEndingDirectorySeparator(folder) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    private static IOException IntoItself(string folder, string verb) =>
        new(Say($"Mappen \"{Path.GetFileName(folder)}\" kan ikke {verb} ind i sig selv.", $"The folder \"{Path.GetFileName(folder)}\" cannot be {verb} into itself."));
}
