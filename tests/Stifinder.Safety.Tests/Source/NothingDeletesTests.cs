using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace Stifinder.Safety.Tests.Source;

/// <summary>
/// Reads the program's own source. "Nothing is deleted permanently" is easier to keep when a new line that deletes or
/// overwrites cannot come in without somebody writing here why it is right.
/// </summary>
public sealed partial class NothingDeletesTests
{
    /// <summary>
    /// The places where it is right, by file. Only for the program's own files, for folders that are empty, and for the
    /// Recycle Bin. A line here is a promise that somebody has looked: never add one for a file that belongs to the user.
    /// </summary>
    private static readonly IReadOnlyList<Allowed> AllowList =
    [
        new("Stifinder.Core/Ai/KeyStore.cs", "File.Delete(paths.SecretFile)", "The program's own key file, when the user removes the key."),
        new("Stifinder.Core/Ai/KeyStore.cs", "File.Move(temporary, paths.SecretFile, overwrite: true)", "The program's own key file: written beside it and then swapped."),
        new("Stifinder.Core/Settings/SettingsStore.cs", "File.Copy(paths.SettingsFile, paths.SettingsFile + \".ødelagt\", overwrite: true)", "A copy of the program's own broken settings."),
        new("Stifinder.Core/Settings/SettingsStore.cs", "File.Move(temporary, file, overwrite: true)", "The program's own settings and the copy of them: written beside them and then swapped."),
        new("Stifinder.Core/Tidy/TidyService.cs", "Directory.Delete(folder, recursive: false)", "A folder the tidy-up made itself. Windows refuses when there is anything in it."),
        new("Stifinder.App/Composition.cs", "Directory.Delete(DemoFolder, recursive: true)", "The demo's own settings in %TEMP%\\stifinder-demo. The name is fixed, and links in it are not followed."),
        new("Stifinder.App/Debugging/Outside.cs", "File.Delete(request)", "Only in debug builds: the test script's own note, bed-om.txt, in the folder STIFINDER_DATA points to. It is gone when it has been answered."),
        new("Stifinder.App/Shell/Log.cs", "File.Move(_file, _file + \".gammel\", overwrite: true)", "The program's own log, when it is full."),
        new("Stifinder.App/Shell/UiState.cs", "File.Move(_file + \".ny\", _file, overwrite: true)", "Where the window was: written beside it and then swapped."),
        new("Stifinder.Core/Indexing/CrashGuard.cs", "File.Delete(_path)", "The note about which file is being read, in the program's own folder."),
        new("Stifinder.Core/Indexing/DatabaseWriter.cs", "IndexDatabase.Delete(databasePath)", "The program's own index, when it is made again."),
        new("Stifinder.Core/Indexing/FileIndexer.cs", "IndexDatabase.Delete(_paths.IndexDatabase)", "The program's own index, when it is broken and is made again."),
        new("Stifinder.Core/Indexing/FileIndexer.cs", "_paths.IndexDatabase + \".laas\"", "The program's own empty lock file, gone when the program ends."),
        new("Stifinder.Core/Indexing/IndexDatabase.cs", "Delete(path)", "The program's own index, when it is made again."),
        new("Stifinder.Core/Indexing/IndexDatabase.cs", "File.Delete(path + \"-wal\")", "SQLite's own file beside the index."),
        new("Stifinder.Core/Indexing/IndexDatabase.cs", "File.Delete(path + \"-shm\")", "SQLite's own file beside the index."),
        new("Stifinder.Core/Indexing/IndexDatabase.cs", "public static void Delete(string path)", "The method that the lines above call."),
        new("Stifinder.Core/Indexing/IndexLog.cs", "File.Move(path, path + \".gammel\", overwrite: true)", "The program's own log, when it is full."),
        new("Stifinder.Core/Windows/ShellFileOperation.cs", "void DeleteItems(IntPtr items);", "Only the declaration. The interface has to have it in this place, and nothing calls it."),
        new("Stifinder.Core/Windows/ShellFileOperation.cs", "DeleteItem(", "To the Recycle Bin. The flags are checked in a test of their own below."),
    ];

    private sealed record Allowed(string File, string Code, string Reason);

    public static TheoryData<string> CodeThatDeletes =>
    [
        "File.Delete(path);",
        "Directory.Delete(folder, true);",
        "new FileInfo(path).Delete();",
        "folder.Delete(recursive: true);",
        "System.IO.File.Delete (path);",
        "files.ForEach(File.Delete);",
        "DeleteFileW(path);",
        "NativeMethods.DeleteFile(path);",
        "FileSystem.DeleteDirectory(path, UIOption.OnlyErrorDialogs);",
        "RemoveDirectory(path);",
        "operation.DeleteItem(item, null);",
        "operation.DeleteItems(items);",
        "SHFileOperation(ref operation);",
        "SHEmptyRecycleBin(0, null, 1);",
        "new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None, 1, FileOptions.DeleteOnClose);",
        "SetFileInformationByHandle(handle, 4, ref info, 1);",
        "Process.Start(\"cmd\", $\"/c del {path}\");",
        "Process.Start(\"cmd\", \"/c rmdir /s \" + path);",
        "Run(\"rd /s /q \" + path);",
        "Run(\"Remove-Item \" + path);",
        "File.Move(from, to, overwrite: true);",
        "File.Move(from, to, true);",
        "File.Copy(from, to, true);",
        "file.CopyTo(to, true);",
        "File.Replace(from, to, null);",
        "MoveFileEx(from, to, 1);",
        "new FileStream(path, FileMode.Truncate);",
    ];

    public static TheoryData<string> HarmlessCode =>
    [
        "// File.Delete(path) would be wrong here",
        "/// <summary>Never uses File.Delete.</summary>",
        "command.CommandText = \"DELETE FROM filer WHERE id = $id\";",
        "var deleted = events.Count(change => change.Type == Deleted);",
        "watcher.Deleted += OnDeleted;",
        "File.Move(from, to);",
        "File.Move(from, to, overwrite: false);",
        "dictionary.Remove(path);",
        "var model = \"del af aftalen\";",
        "Directory.CreateDirectory(folder);",
    ];

    [Fact]
    public void Every_line_that_can_delete_or_overwrite_is_on_the_list()
    {
        var unknown = Findings().Where(finding => !AllowList.Any(allowed => Covers(allowed, finding))).ToList();

        Assert.True(unknown.Count == 0, "Not on the list. Use the Recycle Bin, or add the line with the reason when it is only about the program's own files:\n"
            + string.Join('\n', unknown.Select(finding => $"{finding.File}({finding.Line}): {finding.Code}")));
    }

    [Fact]
    public void Every_line_on_the_list_is_still_in_the_source()
    {
        var findings = Findings();

        Assert.DoesNotContain(AllowList, allowed => !findings.Any(finding => Covers(allowed, finding)));
    }

    [Fact]
    public void Windows_own_delete_is_only_used_with_the_Recycle_Bin_and_a_warning()
    {
        // Without these flags IFileOperation and SHFileOperation delete for good when the bin cannot take the file.
        var files = Sources().Where(file => ShellDelete().IsMatch(Code(file.Text))).ToList();

        Assert.NotEmpty(files);
        Assert.All(files, file =>
        {
            Assert.Matches("(?i)flags.*(AllowUndo|ALLOWUNDO)", file.Text);
            Assert.Matches("(?i)flags.*(WantNukeWarning|WANTNUKEWARNING)", file.Text);
            Assert.Matches("(?i)flags.*(RecycleOnDelete|RECYCLEONDELETE)", file.Text);
        });
    }

    [Theory]
    [MemberData(nameof(CodeThatDeletes))]
    public void Sees(string code) => Assert.True(IsDangerous(Code(code)));

    [Theory]
    [MemberData(nameof(HarmlessCode))]
    public void Does_not_mind(string code) => Assert.False(IsDangerous(Code(code)));

    private static bool Covers(Allowed allowed, (string File, int Line, string Code) finding) =>
        finding.File == allowed.File && finding.Code.Contains(allowed.Code, StringComparison.Ordinal);

    private static bool IsDangerous(string line) => Deletes().IsMatch(line) || Overwrites().IsMatch(line) || Commands().IsMatch(line);

    private static List<(string File, int Line, string Code)> Findings() =>
        [.. Sources().SelectMany(file => file.Text.Split('\n').Select((line, i) => (file.File, i + 1, Code: Code(line).Trim())).Where(line => IsDangerous(line.Code)))];

    /// <summary>A line without its comment. A "//" in an address inside a string does no harm here.</summary>
    private static string Code(string text) => Comment().Replace(text, "");

    private static List<(string File, string Text)> Sources([CallerFilePath] string here = "")
    {
        var source = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "..", "src"));
        var files = Directory.GetFiles(source, "*.cs", SearchOption.AllDirectories)
            .Select(path => (Path.GetRelativePath(source, path).Replace('\\', '/'), File.ReadAllText(path)))
            .ToList();
        Assert.NotEmpty(files);
        return files;
    }

    [GeneratedRegex(@"\bDelete\s*\((?!\))|\)\.Delete\s*\(\s*\)|\bFile\.Delete\b|\bDirectory\.Delete\b|\b(DeleteFile|DeleteDirectory|RemoveDirectory)\w?\s*\(|\bDeleteItems?\s*\(|\bSHFileOperation\w?\s*\(|\bSHEmptyRecycleBin\w?\s*\(|\bDeleteOnClose\b|\bSetFileInformationByHandle\s*\(")]
    private static partial Regex Deletes();

    [GeneratedRegex(@"overwrite:\s*true|\b(Move|Copy|CopyTo|MoveTo)\s*\(.*,\s*true\s*\)|\bFile\.Replace\s*\(|\bMoveFileEx\w?\s*\(|\bFileMode\.Truncate\b")]
    private static partial Regex Overwrites();

    /// <summary>Commands for a shell. "del" is also a Danish word, so it has to look like a command.</summary>
    [GeneratedRegex(@"(/c\s+|""\s*)(del|erase)\s+(/|\{|\\?""|%)|\brmdir\b|\brd\s+/|Remove-Item")]
    private static partial Regex Commands();

    [GeneratedRegex(@"\bDeleteItems?\s*\(|\bSHFileOperation\w?\s*\(")]
    private static partial Regex ShellDelete();

    [GeneratedRegex(@"(^|\s)//.*$", RegexOptions.Multiline)]
    private static partial Regex Comment();
}
