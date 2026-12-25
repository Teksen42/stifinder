using System.Diagnostics;
using Stifinder.Core.Model;
using Stifinder.Core.Windows;

namespace Stifinder.Core.Tests.Windows;

public sealed class ProjectsTests
{
    private const string Home = @"C:\Users\test";
    private static readonly DateTime Start = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private readonly FakeIndex _index = new();
    private readonly List<string> _probed = [];
    private readonly HashSet<string> _gitOnDisk = new(StringComparer.OrdinalIgnoreCase);

    [Fact]
    public void An_empty_index_has_no_projects()
    {
        Assert.Empty(Create().Recent());
    }

    [Theory]
    [InlineData("Handin.sln", ProjectKind.DotNet)]
    [InlineData("Handin.slnx", ProjectKind.DotNet)]
    [InlineData("Handin.csproj", ProjectKind.DotNet)]
    [InlineData("pom.xml", ProjectKind.Java)]
    [InlineData("build.gradle.kts", ProjectKind.Java)]
    [InlineData("package.json", ProjectKind.JavaScript)]
    [InlineData("pyproject.toml", ProjectKind.Python)]
    [InlineData("pubspec.yaml", ProjectKind.Mobile)]
    [InlineData(".git", ProjectKind.Other)]
    public void A_project_file_makes_the_folder_a_project(string marker, ProjectKind kind)
    {
        Add($@"{Home}\kode\opgave\{marker}", day: 3);

        Assert.Equal([new ProjectInfo($@"{Home}\kode\opgave", "opgave", kind, Start.AddDays(3))], Create().Recent());
    }

    [Fact]
    public void Folders_without_code_are_not_projects()
    {
        Add($@"{Home}\Dokumenter\noter\a.docx", day: 1);
        Add($@"{Home}\Dokumenter\noter\script.py", day: 1);

        Assert.Empty(Create().Recent());
    }

    [Fact]
    public void The_most_recently_changed_project_comes_first_and_the_list_is_cut()
    {
        Add($@"{Home}\a\package.json", day: 1);
        Add($@"{Home}\b\package.json", day: 1);
        Add($@"{Home}\b\src\dybt\nede.ts", day: 9);
        Add($@"{Home}\c\package.json", day: 5);

        var projects = Create();

        Assert.Equal(["b", "c", "a"], projects.Recent().Select(project => project.Name));
        Assert.Equal(Start.AddDays(9), projects.Recent()[0].LastChangedUtc);
        Assert.Equal(["b"], projects.Recent(1).Select(project => project.Name));
        Assert.Empty(projects.Recent(0));
    }

    /// <summary>A folder's own time changes when anything in it is renamed, so only files count.</summary>
    [Fact]
    public void The_time_comes_from_files_and_not_from_folders()
    {
        Add($@"{Home}\a\package.json", day: 1);
        AddFolder($@"{Home}\a\src", day: 20);

        Assert.Equal(Start.AddDays(1), Assert.Single(Create().Recent()).LastChangedUtc);
    }

    [Fact]
    public void A_project_inside_another_belongs_to_the_outer_one()
    {
        AddFolder($@"{Home}\stort\.git", day: 1);
        Add($@"{Home}\stort\web\package.json", day: 2);
        Add($@"{Home}\stort\api\api.csproj", day: 7);
        Add($@"{Home}\stort-andet\package.json", day: 3);

        var recent = Create().Recent();

        Assert.Equal(["stort", "stort-andet"], recent.Select(project => project.Name));
        Assert.Equal(Start.AddDays(7), recent[0].LastChangedUtc);
    }

    /// <summary>Without this, one package.json on the desktop would swallow every project the user has.</summary>
    [Fact]
    public void The_users_own_folders_are_never_projects()
    {
        Add($@"{Home}\package.json", day: 30);
        Add($@"{Home}\Skrivebord\package.json", day: 30);
        Add(@"C:\package.json", day: 30);
        Add($@"{Home}\Skrivebord\rigtigt\pom.xml", day: 2);

        Assert.Equal(["rigtigt"], Create().Recent().Select(project => project.Name));
    }

    [Fact]
    public void The_kind_comes_from_the_project_file_nearest_the_top()
    {
        AddFolder($@"{Home}\p\.git", day: 1);
        Add($@"{Home}\p\a\b\package.json", day: 1);
        Add($@"{Home}\p\en-mappe-med-langt-navn\server.csproj", day: 1);

        Assert.Equal(ProjectKind.DotNet, Assert.Single(Create().Recent()).Kind);
    }

    /// <summary>A plain IntelliJ project has .idea and Java files, and nothing else that says what it is.</summary>
    [Theory]
    [InlineData("java", ProjectKind.Java)]
    [InlineData("cs", ProjectKind.DotNet)]
    [InlineData("py", ProjectKind.Python)]
    [InlineData("ts", ProjectKind.JavaScript)]
    public void Without_a_project_file_the_most_common_language_decides(string extension, ProjectKind kind)
    {
        AddFolder($@"{Home}\p\.idea", day: 1);
        Add($@"{Home}\p\src\a.{extension}", day: 1);
        Add($@"{Home}\p\src\b.{extension}", day: 1);
        Add($@"{Home}\p\src\c.sql", day: 1);
        Add($@"{Home}\p\src\værktøj.js", day: 1);

        Assert.Equal(kind, Assert.Single(Create().Recent()).Kind);
    }

    /// <summary>npm can put node_modules right in the user profile, and every package in it has a package.json.</summary>
    [Fact]
    public void Packages_and_hidden_folders_are_not_projects()
    {
        Add($@"{Home}\node_modules\react\package.json", day: 1);
        Add($@"{Home}\.vscode\extensions\noget\package.json", day: 1);
        AddFolder($@"{Home}\node_modules\andet", day: 1);
        _gitOnDisk.Add($@"{Home}\node_modules\andet");

        Assert.Empty(Create().Recent());
    }

    [Fact]
    public void An_android_manifest_or_xcode_project_makes_it_mobile()
    {
        Add($@"{Home}\app\build.gradle", day: 1);
        Add($@"{Home}\app\app\src\main\AndroidManifest.xml", day: 1);
        Add($@"{Home}\expo\package.json", day: 1);
        Add($@"{Home}\expo\eas.json", day: 1);

        Assert.All(Create().Recent(), project => Assert.Equal(ProjectKind.Mobile, project.Kind));
    }

    /// <summary>The index may leave .git out, and a project can have nothing else.</summary>
    [Fact]
    public void Git_folders_the_index_does_not_have_are_found_on_the_disk()
    {
        AddFolder($@"{Home}\rapport", day: 1);
        Add($@"{Home}\rapport\main.tex", day: 4);
        _gitOnDisk.Add($@"{Home}\rapport");

        Assert.Equal(new ProjectInfo($@"{Home}\rapport", "rapport", ProjectKind.Other, Start.AddDays(4)), Assert.Single(Create().Recent()));
    }

    [Fact]
    public void The_disk_is_only_asked_again_about_folders_that_have_changed()
    {
        AddFolder($@"{Home}\a", day: 1);
        AddFolder($@"{Home}\b", day: 1);
        var projects = Create();
        projects.Recent();
        Assert.Equal(2, _probed.Count(folder => folder is $@"{Home}\a" or $@"{Home}\b"));
        _probed.Clear();

        _index.Entries.RemoveAt(1);
        AddFolder($@"{Home}\b", day: 2);
        _gitOnDisk.Add($@"{Home}\b");
        _index.Version++;

        Assert.Equal(["b"], projects.Recent().Select(project => project.Name));
        Assert.DoesNotContain($@"{Home}\a", _probed);
    }

    [Fact]
    public void The_answer_is_kept_until_the_index_changes()
    {
        Add($@"{Home}\a\package.json", day: 1);
        var projects = Create();
        projects.Recent();
        projects.Recent();
        Assert.Equal(1, _index.Snapshots);

        Add($@"{Home}\b\package.json", day: 1);
        _index.Version++;

        Assert.Equal(2, projects.Recent().Count);
        Assert.Equal(2, _index.Snapshots);
    }

    [Fact]
    public void Fifty_thousand_entries_are_no_problem()
    {
        for (var project = 0; project < 100; project++)
        {
            Add($@"{Home}\kode\projekt{project}\package.json", day: 1);
            for (var folder = 0; folder < 20; folder++)
            {
                AddFolder($@"{Home}\kode\projekt{project}\src\lag{folder}", day: 1);
                for (var file = 0; file < 24; file++)
                {
                    Add($@"{Home}\kode\projekt{project}\src\lag{folder}\fil{file}.ts", day: 1);
                }
            }
        }

        Assert.True(_index.Entries.Count > 50_000);
        var projects = Create();
        projects.Recent();

        // Normally around 20 ms. The limit is high, and the fastest of three counts, because other work can keep the processor busy.
        var fastest = long.MaxValue;
        for (var attempt = 0; attempt < 3; attempt++)
        {
            _index.Version++;
            var clock = Stopwatch.StartNew();
            Assert.Equal(12, projects.Recent().Count);
            fastest = Math.Min(fastest, clock.ElapsedMilliseconds);
        }

        Assert.True(fastest < 1000, $"Tog {fastest} ms");
    }

    private Projects Create() => new(_index, [Home, $@"{Home}\Skrivebord"], folder =>
    {
        _probed.Add(folder);
        return _gitOnDisk.Contains(folder);
    });

    private void Add(string path, int day) => Add(path, FileKinds.FromExtension(Path.GetExtension(path)), day);

    private void AddFolder(string path, int day) => Add(path, FileKind.Folder, day);

    private void Add(string path, FileKind kind, int day) => _index.Entries.Add(new FileEntry(
        _index.Entries.Count + 1,
        path,
        Path.GetFileName(path),
        Path.GetDirectoryName(path)!,
        kind == FileKind.Folder ? "" : Path.GetExtension(path).TrimStart('.').ToLowerInvariant(),
        kind,
        10,
        Start.AddDays(day),
        Start,
        ContentState.NotApplicable));

    private sealed class FakeIndex : IFileIndex
    {
        public List<FileEntry> Entries { get; } = [];

        public int Snapshots { get; private set; }

        public int Version { get; set; }

        public IndexProgress Progress => new(Entries.Count, 0, 0, false, null);

        public event EventHandler? Changed
        {
            add { }
            remove { }
        }

        public IReadOnlyList<FileEntry> Snapshot()
        {
            Snapshots++;
            return [.. Entries];
        }

        public IReadOnlyDictionary<long, double> SearchContent(IReadOnlyCollection<string> normalizedTerms, int limit = 2000) =>
            new Dictionary<long, double>();

        public string? GetText(long fileId) => null;

        public FileEntry? Find(string path) => null;
    }
}
