using System.Security.Cryptography;
using Stifinder.Core;
using Stifinder.Fixtures;

namespace Stifinder.Safety.Tests.Support;

/// <summary>
/// A folder of its own for one test, with the places a test needs side by side: the user's folder, the program's
/// own data, a pretend Recycle Bin and a neighbour nobody is allowed to touch.
/// </summary>
public sealed class Sandbox : IDisposable
{
    public Sandbox()
    {
        Path = Directory.CreateDirectory(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "stifinder-sikkerhed-" + Guid.NewGuid().ToString("N")[..12])).FullName;
        // Some folders down, so a target such as "..\..\Windows" is still inside the sandbox when it gets through.
        UserProfile = System.IO.Path.Combine(Path, "hjem", "bruger");
        Root = Directory.CreateDirectory(System.IO.Path.Combine(UserProfile, "Rodet mappe")).FullName;
        Bin = Directory.CreateDirectory(System.IO.Path.Combine(Path, "papirkurv")).FullName;
        Neighbour = Directory.CreateDirectory(System.IO.Path.Combine(Path, "nabo")).FullName;
        File.WriteAllText(System.IO.Path.Combine(Neighbour, "naboens fil.txt"), "naboens fil");
        Data = new AppPaths(System.IO.Path.Combine(Path, "data"));
    }

    public string Path { get; }

    /// <summary>Plays C:\Users\name.</summary>
    public string UserProfile { get; }

    /// <summary>The folder that is indexed or tidied.</summary>
    public string Root { get; }

    public string Bin { get; }

    /// <summary>Beside the root. Whatever a test does, this must be the same afterwards.</summary>
    public string Neighbour { get; }

    public AppPaths Data { get; }

    /// <summary>Writes a file in the root and returns its full path.</summary>
    public string Write(string relativePath, string content)
    {
        var path = System.IO.Path.Combine(Root, relativePath);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        File.WriteAllText(LongPath.Of(path), content);
        return path;
    }

    /// <summary>A file from some weeks ago. The plan leaves out what was changed today, because it may still be in use.</summary>
    public string WriteOld(string relativePath, string content)
    {
        var path = Write(relativePath, content);
        File.SetLastWriteTimeUtc(LongPath.Of(path), DateTime.UtcNow.AddDays(-20));
        return path;
    }

    public string In(string relativePath) => System.IO.Path.Combine(Root, relativePath);

    public void Dispose()
    {
        // The long form also reaches names that end in a space. Links are removed without following them.
        var all = LongPath.Of(Path);
        for (var attempt = 0; attempt < 20 && Directory.Exists(all); attempt++)
        {
            try
            {
                Directory.Delete(all, recursive: true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                foreach (var (_, file) in Tree.Files(Path).Where(file => (file.File.Attributes & FileAttributes.ReadOnly) != 0).ToList())
                {
                    file.Attributes = FileAttributes.Normal;
                }

                Thread.Sleep(20);
            }
        }
    }
}

/// <summary>What is in a folder: relative path to a fingerprint of the content. Links to other folders are not followed.</summary>
public static class Tree
{
    public static SortedDictionary<string, string> Of(string folder)
    {
        var result = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var (relative, file) in Files(folder))
        {
            result[relative] = Fingerprint(file.FullName);
        }

        return result;
    }

    public static IEnumerable<(string Relative, FileInfo File)> Files(string folder)
    {
        var waiting = new Stack<(string Directory, string Relative)>([(LongPath.Of(folder), "")]);
        while (waiting.TryPop(out var next))
        {
            foreach (var entry in new DirectoryInfo(next.Directory).EnumerateFileSystemInfos("*", new EnumerationOptions { AttributesToSkip = FileAttributes.None }))
            {
                if (entry is FileInfo file)
                {
                    yield return (next.Relative + entry.Name, file);
                }
                else if ((entry.Attributes & FileAttributes.ReparsePoint) == 0)
                {
                    waiting.Push((entry.FullName, next.Relative + entry.Name + "\\"));
                }
            }
        }
    }

    /// <summary>The fingerprints of all files in the folders, sorted, with a copy counted as often as it is there.</summary>
    public static IReadOnlyList<string> Contents(params string[] folders) =>
        [.. folders.SelectMany(folder => Of(folder).Values).Order(StringComparer.Ordinal)];

    /// <summary>Only the files below subfolders, not those directly in the folder.</summary>
    public static IReadOnlyDictionary<string, string> Below(string folder) =>
        Of(folder).Where(file => file.Key.Contains('\\', StringComparison.Ordinal)).ToDictionary(file => file.Key, file => file.Value, StringComparer.Ordinal);

    private static string Fingerprint(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return Convert.ToHexString(SHA256.HashData(stream))[..16];
    }
}
