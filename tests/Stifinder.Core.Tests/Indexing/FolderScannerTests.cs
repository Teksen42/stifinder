using System.Diagnostics;
using Stifinder.Core.Indexing;
using Stifinder.Core.Windows;

namespace Stifinder.Core.Tests.Indexing;

public sealed class FolderScannerTests : IDisposable
{
    private readonly TempFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    [Fact]
    public void Finds_files_and_folders_with_their_facts()
    {
        var file = _folder.Write(@"Skole\Noter.txt", "hej");
        var changed = new DateTime(2024, 3, 4, 5, 6, 7, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(file, changed);

        var items = Scan();

        Assert.Equal([@"Skole", @"Skole\Noter.txt"], Names(items));
        var item = items.Single(i => !i.IsFolder);
        Assert.Equal(file, item.Path);
        Assert.Equal(3, item.Size);
        Assert.Equal(changed, item.ModifiedUtc);
        Assert.Equal(DateTimeKind.Utc, item.ModifiedUtc.Kind);
        Assert.False(item.IsCloudOnly);
    }

    [Theory]
    [InlineData("node_modules")]
    [InlineData(".git")]
    [InlineData(".gradle")]
    [InlineData(".idea")]
    [InlineData(".vs")]
    [InlineData("venv")]
    [InlineData(".venv")]
    [InlineData("__pycache__")]
    [InlineData("$RECYCLE.BIN")]
    [InlineData("AppData")]
    [InlineData(".dart_tool")]
    [InlineData(".next")]
    [InlineData(".expo")]
    [InlineData("Node_Modules")]
    public void Skips_folders_that_programs_fill(string name)
    {
        _folder.Write($@"projekt\{name}\indhold.txt");
        _folder.Write(@"projekt\læs.txt");

        Assert.Equal([@"projekt", @"projekt\læs.txt"], Names(Scan()));
    }

    [Theory]
    [InlineData("App.csproj", "bin")]
    [InlineData("App.csproj", "obj")]
    [InlineData("pom.xml", "target")]
    [InlineData("build.gradle.kts", "build")]
    [InlineData("package.json", "dist")]
    [InlineData("package.json", "build")]
    [InlineData("Cargo.toml", "target")]
    [InlineData("Podfile", "Pods")]
    public void Skips_build_output_next_to_a_project_file(string project, string output)
    {
        _folder.Write($@"app\{project}");
        _folder.Write($@"app\{output}\resultat.txt");

        Assert.Equal([@"app", $@"app\{project}"], Names(Scan()));
    }

    [Theory]
    [InlineData("bin")]
    [InlineData("obj")]
    [InlineData("build")]
    [InlineData("dist")]
    [InlineData("target")]
    public void Keeps_the_users_own_folder_with_such_a_name(string name)
    {
        _folder.Write($@"Papirer\{name}\faktura.txt");

        Assert.Contains($@"Papirer\{name}\faktura.txt", Names(Scan()));
    }

    [Fact]
    public void Skips_bin_deeper_inside_a_project_but_keeps_a_source_folder_called_build()
    {
        _folder.Write(@"app\package.json");
        _folder.Write(@"app\tools\bin\x.txt");
        _folder.Write(@"app\src\build\Trin.ts");

        var names = Names(Scan());

        Assert.DoesNotContain(@"app\tools\bin", names);
        Assert.Contains(@"app\src\build\Trin.ts", names);
    }

    /// <summary>A stray package.json on the desktop must not turn everything below it into a project.</summary>
    [Fact]
    public void A_project_file_in_the_root_only_counts_for_its_neighbours()
    {
        _folder.Write("package.json");
        _folder.Write(@"dist\x.js");
        _folder.Write(@"Papirer\bin\faktura.txt");

        var names = Names(Scan());

        Assert.DoesNotContain("dist", names);
        Assert.Contains(@"Papirer\bin\faktura.txt", names);
    }

    [Fact]
    public void A_virtual_environment_is_known_by_its_file()
    {
        _folder.Write(@"kode\miljø\pyvenv.cfg");
        _folder.Write(@"kode\miljø\Lib\x.py");

        Assert.Equal([@"kode"], Names(Scan()));
    }

    [Fact]
    public void A_conda_environment_is_known_by_its_folder()
    {
        _folder.Write(@"anaconda3\conda-meta\history");
        _folder.Write(@"anaconda3\Lib\x.py");
        _folder.Write("noter.txt");

        Assert.Equal(["noter.txt"], Names(Scan()));
        Assert.False(new PathProbe(_folder.Path, new ScanRules([])).IsIncluded(_folder.Combine(@"anaconda3\Lib\x.py"), out _));
    }

    /// <summary>A whole drive is chosen to find what the user has put on it, and Windows alone is 300,000 files.</summary>
    [Fact]
    public void On_a_drive_the_programs_are_left_out()
    {
        _folder.Write(@"Windows\System32\license.txt");
        _folder.Write(@"Program Files\App\readme.txt");
        _folder.Write(@"program files (x86)\App\readme.txt");
        _folder.Write(@"ProgramData\App\log.txt");
        _folder.Write(@"ncs\v3\zephyr.c");
        _folder.Write(@"Users\Test\.vscode\extensions\x.json");
        _folder.Write(@"Users\Test\Desktop\Windows\noter.txt");
        _folder.Write(@"Users\Test\Desktop\.skjult\noter.txt");
        _folder.Write(@"kode\app.txt");

        var items = FolderScanner.Scan([_folder.Path], Drive(), TestContext.Current.CancellationToken).Items;

        Assert.Equal(
            [@"Users\Test\Desktop\.skjult\noter.txt", @"Users\Test\Desktop\Windows\noter.txt", @"kode\app.txt"],
            Names(items.Where(item => !item.IsFolder)));
        var probe = new PathProbe(_folder.Path, Drive());
        Assert.False(probe.IsIncluded(_folder.Combine(@"Windows"), out _));
        Assert.False(probe.IsIncluded(_folder.Combine(@"Windows\System32\license.txt"), out _));
        Assert.False(probe.IsIncluded(_folder.Combine(@"Users\Test\.vscode\extensions\x.json"), out _));
        Assert.True(probe.IsIncluded(_folder.Combine(@"Users\Test\Desktop\Windows\noter.txt"), out _));
    }

    [Fact]
    public void A_program_folder_the_user_has_chosen_is_searched_all_the_same()
    {
        _folder.Write(@"Program Files\App\readme.txt");
        _folder.Write(@"Program Files\Andet\readme.txt");
        _folder.Write("noter.txt");
        var chosen = _folder.Combine(@"Program Files\App");
        var scope = new ScanScope(Drive().Roots([_folder.Path, chosen, _folder.Combine("kode")]), Drive());

        Assert.Equal([_folder.Path, chosen], scope.Roots);
        Assert.Equal(chosen, scope.RootOf(Path.Combine(chosen, "readme.txt")));
        Assert.Equal(
            [@"Program Files\App\readme.txt", "noter.txt"],
            Names(FolderScanner.Scan(scope.Roots, scope.Rules, TestContext.Current.CancellationToken).Items));
    }

    [Theory]
    [InlineData(@"C:\Windows\notepad.exe", @"C:\", true)]
    [InlineData(@"c:\windows", @"C:\", true)]
    [InlineData(@"C:\Windows gamle ting\x.txt", @"C:\", false)]
    [InlineData(@"C:\Windows\notepad.exe", @"C:\Windows", false)]
    [InlineData(@"C:\Users\Test\.claude\x.md", @"C:\Users\Test", true)]
    [InlineData(@"C:\Users\Test\.claude\x.md", @"C:\Users\Test\.claude", false)]
    [InlineData(@"C:\Users\Test\Documents\.noter\x.md", @"C:\", false)]
    [InlineData(@"C:\Users", @"C:\", false)]
    [InlineData(@"D:\Program Files\Spil\x.txt", @"D:\", true)]
    [InlineData(@"\\server\deling\Windows\x.txt", @"\\server\deling", false)] // not a drive with Windows on it
    public void Knows_program_folders_by_where_they_lie(string path, string root, bool expected) =>
        Assert.Equal(expected, new ScanRules([]).SkipsByName(path, root));

    [Fact]
    public void Marks_files_inside_projects()
    {
        _folder.Write(@"app\package.json");
        _folder.Write(@"app\assets\logo.png");
        _folder.Write(@"Billeder\ferie.png");

        var items = Scan();

        Assert.True(items.Single(i => i.Name == "logo.png").InProject);
        Assert.False(items.Single(i => i.Name == "ferie.png").InProject);
    }

    [Theory]
    [InlineData("~$Kontrakt.docx")]
    [InlineData("desktop.ini")]
    [InlineData("Thumbs.db")]
    [InlineData(".DS_Store")]
    public void Skips_files_nobody_looks_for(string name)
    {
        _folder.Write(name);
        _folder.Write("Kontrakt.docx");

        Assert.Equal(["Kontrakt.docx"], Names(Scan()));
    }

    [Fact]
    public void Skips_hidden_system_files_but_keeps_hidden_ones()
    {
        var system = _folder.Write("system.txt");
        var hidden = _folder.Write("skjult.txt");
        File.SetAttributes(system, FileAttributes.Hidden | FileAttributes.System);
        File.SetAttributes(hidden, FileAttributes.Hidden);

        Assert.Equal(["skjult.txt"], Names(Scan()));
    }

    [Fact]
    public void Skips_the_excluded_folders()
    {
        _folder.Write(@"a\privat\x.txt");
        _folder.Write(@"a\privat2\y.txt");

        var names = Names(Scan(excluded: [_folder.Combine(@"A\Privat") + @"\"]));

        Assert.Equal([@"a", @"a\privat2", @"a\privat2\y.txt"], names);
    }

    [Fact]
    public void Never_follows_a_junction()
    {
        using var outside = new TempFolder();
        outside.Write("udenfor.txt");
        _folder.Write(@"a\inde.txt");
        Junction(_folder.Combine(@"a\genvej"), outside.Path);
        Junction(_folder.Combine(@"a\ring"), _folder.Path); // a loop

        Assert.Equal([@"a", @"a\inde.txt"], Names(Scan()));

        Directory.Delete(_folder.Combine(@"a\genvej"));
        Directory.Delete(_folder.Combine(@"a\ring"));
    }

    [Fact]
    public void Reads_paths_longer_than_260_characters()
    {
        var relative = string.Join('\\', Enumerable.Repeat("en mappe med et langt navn der fylder godt", 9)) + @"\dyb.txt";
        var path = _folder.Write(relative, "x");
        Assert.True(path.Length > 300);

        Assert.Contains(relative, Names(Scan()));
    }

    [Fact]
    public void A_folder_without_access_does_not_stop_the_scan()
    {
        _folder.Write(@"a\før.txt");
        _folder.Write(@"lukket\hemmelig.txt");
        _folder.Write(@"å\efter.txt");
        var closed = _folder.Combine("lukket");
        Run("icacls", $"\"{closed}\" /deny \"{User}:(RX)\"");
        try
        {
            var result = FolderScanner.Scan([_folder.Path], new ScanRules([]), TestContext.Current.CancellationToken);

            var names = Names(result.Items);
            Assert.Contains(@"a\før.txt", names);
            Assert.Contains(@"å\efter.txt", names);
            Assert.Contains("lukket", names);
            Assert.DoesNotContain(@"lukket\hemmelig.txt", names);
            Assert.Equal([closed], result.Unreadable);
        }
        finally
        {
            Run("icacls", $"\"{closed}\" /remove:d \"{User}\"");
        }
    }

    [Fact]
    public void A_missing_root_gives_nothing()
    {
        var result = FolderScanner.Scan([_folder.Combine("findes ikke")], new ScanRules([]), TestContext.Current.CancellationToken);

        Assert.Empty(result.Items);
        Assert.Empty(result.Unreadable);
    }

    [Theory]
    [InlineData(0xA0000003, true)] // junction
    [InlineData(0xA000000C, true)] // symbolic link
    [InlineData(0xA000001D, true)] // link made by Linux
    [InlineData(0x9000001A, false)] // OneDrive
    [InlineData(0x9000701A, false)] // OneDrive with a state
    [InlineData(0x80000013, false)] // deduplicated
    public void Tells_links_from_onedrive_files(uint tag, bool isLink) => Assert.Equal(isLink, ReparseTag.IsLink(tag));

    [Fact]
    public void Marks_a_file_that_is_offline()
    {
        var file = _folder.Write("sky.txt", "x");
        File.SetAttributes(file, FileAttributes.Offline);

        Assert.True(Scan().Single().IsCloudOnly);
    }

    [Fact]
    public void A_single_path_is_judged_by_the_same_rules()
    {
        _folder.Write(@"app\package.json");
        _folder.Write(@"app\dist\x.js");
        _folder.Write(@"app\src\y.js");
        _folder.Write(@"app\node_modules\z.js");
        _folder.Write(@"Papirer\bin\faktura.txt");
        var rules = new ScanRules([_folder.Combine("udeladt")]);
        var probe = new PathProbe(_folder.Path, rules);

        Assert.True(probe.IsIncluded(_folder.Combine(@"app\src\y.js"), out var inProject));
        Assert.True(inProject);
        Assert.True(probe.IsIncluded(_folder.Combine(@"Papirer\bin\faktura.txt"), out inProject));
        Assert.False(inProject);
        Assert.False(probe.IsIncluded(_folder.Combine(@"app\dist\x.js"), out _));
        Assert.False(probe.IsIncluded(_folder.Combine(@"app\dist"), out _));
        Assert.False(probe.IsIncluded(_folder.Combine(@"app\node_modules\z.js"), out _));
        Assert.False(probe.IsIncluded(_folder.Combine(@"udeladt\x.txt"), out _));
        Assert.False(probe.IsIncluded(_folder.Combine("~$x.docx"), out _));
    }

    private static string User => $@"{Environment.UserDomainName}\{Environment.UserName}";

    private IReadOnlyList<ScannedItem> Scan(params string[] excluded) =>
        FolderScanner.Scan([_folder.Path], new ScanRules(excluded), TestContext.Current.CancellationToken).Items;

    private ScanRules Drive() => new([], drive: _folder.Path);

    private string[] Names(IEnumerable<ScannedItem> items) =>
        [.. items.Select(item => Path.GetRelativePath(_folder.Path, item.Path)).Order(StringComparer.Ordinal)];

    private static void Junction(string link, string target) => Run("cmd", $"/c mklink /J \"{link}\" \"{target}\"");

    private static void Run(string program, string arguments)
    {
        using var process = Process.Start(new ProcessStartInfo(program, arguments) { CreateNoWindow = true, RedirectStandardOutput = true })!;
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
    }
}
