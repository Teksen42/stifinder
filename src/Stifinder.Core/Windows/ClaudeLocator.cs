using System.Runtime.InteropServices;

namespace Stifinder.Core.Windows;

/// <summary>Finds Claude Code: the app for Windows, and the program for the terminal.</summary>
internal static partial class ClaudeLocator
{
    private const string Exe = "claude.exe";

    // The name of the app's package. Windows makes the last part from the publisher's signature.
    private const string Package = "Claude_pzs8sxrjxfjjc";

    /// <summary>The app, which is a package in Windows, or an ordinary program when it was installed before it became one.</summary>
    public static string? App(EditorPlaces places)
    {
        IEnumerable<string?> candidates =
        [
            places.ClaudePackage() is { } folder ? Path.Combine(folder, "app", Exe) : null,
            .. places.RegistryRoots.Select(root =>
            {
                using var key = root.OpenSubKey(@"Software\Classes\claude\shell\open\command");
                return key?.GetValue(null) is string command && command.Split('"') is ["", var program, ..] ? program : null;
            }),
        ];
        return candidates.FirstOrDefault(IsClaude);
    }

    public static string? Terminal(EditorPlaces places)
    {
        // The app has put short cuts of its own in WindowsApps, and they open the app.
        var folders = places.SearchPath.Select(folder => Path.TrimEndingDirectorySeparator(folder.Trim().Trim('"')))
            .Where(folder => Path.IsPathFullyQualified(folder) && !folder.EndsWith(@"\WindowsApps", StringComparison.OrdinalIgnoreCase))
            .ToList();
        IEnumerable<string> candidates =
        [
            Path.Combine(places.Home, ".local", "bin", Exe),
            .. folders.Select(folder => Path.Combine(folder, Exe)),
            .. folders.Select(folder => Path.Combine(folder, "node_modules", "@anthropic-ai", "claude-code", "bin", Exe)), // npm
        ];
        return candidates.FirstOrDefault(IsClaude);
    }

    /// <summary>Where Windows has put the app. The folder has the version in its name, so it moves with every update.</summary>
    public static unsafe string? PackageFolder()
    {
        const int moreData = 122;
        uint count = 0;
        uint length = 0;
        if (GetPackagesByPackageFamily(Package, ref count, null, ref length, null) != moreData || count == 0)
        {
            return null;
        }

        var names = stackalloc char*[(int)count];
        var letters = new char[length];
        var path = new char[1024];
        var pathLength = (uint)path.Length;
        fixed (char* buffer = letters)
        {
            return GetPackagesByPackageFamily(Package, ref count, names, ref length, buffer) == 0 && count > 0
                && GetPackagePathByFullName(new string(names[0]), ref pathLength, path) == 0
                ? new string(path, 0, (int)pathLength - 1)
                : null;
        }
    }

    private static bool IsClaude(string? program) =>
        Path.IsPathFullyQualified(program ?? "") && Path.GetFileName(program)!.Equals(Exe, StringComparison.OrdinalIgnoreCase) && File.Exists(program);

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static unsafe partial int GetPackagesByPackageFamily(string family, ref uint count, char** names, ref uint length, char* buffer);

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int GetPackagePathByFullName(string fullName, ref uint length, [Out] char[] path);
}
