using Stifinder.Core.Settings;
using Stifinder.Core.Tidy;

namespace Stifinder.Core.Tests.Tidy;

public sealed class TidyRefusalTests : IDisposable
{
    private readonly TidyHarness _h = new();

    public void Dispose() => _h.Dispose();

    public static TheoryData<string> PlacesOnThisComputer()
    {
        var profile = KnownFolders.UserProfile;
        return new TheoryData<string>(
        [
            Path.GetPathRoot(profile)!,
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32"),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            Path.Combine(profile, "AppData"),
            Path.GetTempPath(),
            profile,
            profile.ToUpperInvariant() + "\\",
            Path.GetDirectoryName(profile)!,
        ]);
    }

    /// <summary>The real places, only looked at. A plan never changes anything, and these must not even get one.</summary>
    [Theory]
    [MemberData(nameof(PlacesOnThisComputer))]
    public void The_computers_own_places_are_refused(string folder)
    {
        var guard = new TidyGuard(ProtectedPlaces.OnThisComputer(_h.Paths));

        Assert.False(string.IsNullOrWhiteSpace(guard.Refuse(folder)));
    }

    [Fact]
    public void The_root_of_onedrive_is_refused_but_not_the_folders_in_it()
    {
        var oneDrive = _h.Temp.Combine("OneDrive - Skolen");
        var places = ProtectedPlaces.ForUser(_h.Temp.Path, [oneDrive], []);
        Directory.CreateDirectory(Path.Combine(oneDrive, "Studie"));
        var guard = new TidyGuard(places);

        Assert.Contains("OneDrive", guard.Refuse(oneDrive), StringComparison.Ordinal);
        Assert.Null(guard.Refuse(Path.Combine(oneDrive, "Studie")));
        Assert.Null(guard.Refuse(Path.Combine(_h.Temp.Path, "Downloads")));
        Assert.NotNull(guard.Refuse(Path.Combine(_h.Temp.Path, "AppData", "Roaming", "Noget")));
    }

    [Fact]
    public async Task The_programs_own_data_is_refused()
    {
        var plan = await _h.Service.PlanAsync(_h.Paths.Root, false, TestContext.Current.CancellationToken);

        Assert.NotNull(plan.Refusal);
        Assert.Empty(plan.Items);
    }

    [Theory]
    [InlineData("")]
    [InlineData("findes-ikke")]
    [InlineData("ugyldig\0sti")]
    public async Task A_folder_that_is_not_there_is_refused(string name)
    {
        var plan = await _h.Service.PlanAsync(name.Length == 0 ? "" : _h.Root + "\\" + name, false, TestContext.Current.CancellationToken);

        Assert.NotNull(plan.Refusal);
        Assert.Empty(plan.Items);
    }

    [Fact]
    public async Task An_empty_folder_has_nothing_to_tidy_and_that_is_no_refusal()
    {
        await AssertEmpty();

        File.SetAttributes(_h.Add("desktop.ini"), FileAttributes.Hidden | FileAttributes.System);
        await AssertEmpty();

        async Task AssertEmpty()
        {
            var plan = await _h.Plan();
            Assert.Null(plan.Refusal);
            Assert.Empty(plan.Items);
            Assert.Equal("Mappen er tom.", plan.Summary);
        }
    }

    [Theory]
    [InlineData(".git\\HEAD")]
    [InlineData("App.sln")]
    [InlineData("App.slnx")]
    [InlineData("App.csproj")]
    [InlineData("pom.xml")]
    [InlineData("build.gradle")]
    [InlineData("build.gradle.kts")]
    [InlineData("package.json")]
    [InlineData("pyproject.toml")]
    [InlineData(".idea\\workspace.xml")]
    public async Task A_code_project_and_the_folders_in_it_are_refused(string marker)
    {
        var project = _h.Folder("projekt");
        var inside = _h.Folder(@"projekt\src\billeder");
        _h.Add(Path.Combine("projekt", marker));
        _h.Add(@"projekt\src\billeder\a.png");

        foreach (var folder in new[] { project, inside })
        {
            var plan = await _h.Service.PlanAsync(folder, false, TestContext.Current.CancellationToken);
            Assert.Contains("projekt", plan.Refusal, StringComparison.Ordinal);
            Assert.Empty(plan.Items);
        }
    }

    [Fact]
    public async Task A_stray_project_file_does_not_lock_the_downloads_folder()
    {
        _h.AddAll("package.json", "a.png", "b.png", "a.pdf", "b.pdf", "index.js", "app.js");

        var plan = await _h.Plan();

        Assert.Null(plan.Refusal);
        Assert.Equal(["a.pdf", "a.png", "b.pdf", "b.png"], plan.Moves().Keys.Order(StringComparer.Ordinal)); // The code may belong together where it is.
    }

    [Fact]
    public async Task But_a_repository_does()
    {
        _h.Add(@".git\HEAD");
        _h.AddAll("a.png", "b.png", "a.pdf", "b.pdf");

        Assert.NotNull((await _h.Plan()).Refusal);
    }

    [Fact]
    public async Task A_link_to_a_protected_place_is_refused()
    {
        var inside = Path.Combine(_h.Paths.Root, "inde");
        var link = _h.Junction("genvej", inside);
        foreach (var name in new[] { "a.pdf", "b.pdf", "a.jpg", "b.jpg" })
        {
            await File.WriteAllTextAsync(Path.Combine(inside, name), name, TestContext.Current.CancellationToken);
            File.SetLastWriteTimeUtc(Path.Combine(inside, name), TidyHarness.Now.AddDays(-10));
        }

        var plan = await _h.Service.PlanAsync(link, false, TestContext.Current.CancellationToken);
        var outcome = await _h.Service.ExecuteAsync(
            link, [new(Path.Combine(link, "a.pdf"), Model.TidyAction.Move, "Dokumenter", "", true)], null, TestContext.Current.CancellationToken);

        Assert.Equal("Stifinders egne data", plan.Refusal); // The folder has something to tidy, so nothing else can be the reason.
        Assert.Equal(0, outcome.Moved);
        Assert.True(File.Exists(Path.Combine(inside, "a.pdf")));
    }

    [Theory]
    [InlineData("Spil")]
    [InlineData(@"Spil\data\baner")] // Everything below a program belongs to it.
    public async Task A_program_with_its_own_files_is_not_taken_apart(string folder)
    {
        _h.Add(@"Spil\Spil.exe");
        _h.Add(@"Spil\motor.DLL");
        foreach (var name in new[] { "config.json", "levels.json", "logo.png", "ikon.png", "license.txt", "vejledning.txt" })
        {
            _h.Add(Path.Combine(folder, name));
        }

        var plan = await _h.Service.PlanAsync(Path.Combine(_h.Root, folder), false, TestContext.Current.CancellationToken);

        Assert.Contains("Spil.exe", plan.Refusal, StringComparison.Ordinal);
        Assert.Contains("programmet", plan.Refusal, StringComparison.Ordinal);
        Assert.Empty(plan.Items);
    }

    [Fact]
    public async Task A_program_is_no_place_for_other_files()
    {
        _h.Add(@"Billeder\Billeder.exe");
        _h.Add(@"Billeder\motor.dll");
        _h.AddAll("a.png", "b.png", "c.pdf", "d.pdf");

        Assert.Equal(["c.pdf", "d.pdf"], (await _h.Plan()).Moves().Keys.Order(StringComparer.Ordinal));
    }

    /// <summary>The root is a folder like Overførsler here, where installers are what one expects to find.</summary>
    [Theory]
    [InlineData("Spil.exe", "motor.dll", false)]
    [InlineData("ChromeSetup.exe", "motor.dll", true)]
    [InlineData("rufus-4.5.exe", "motor.dll", true)]
    [InlineData("Spil.exe", "motor.txt", true)]
    [InlineData("Spil.txt", "motor.dll", true)]
    public async Task In_the_downloads_folder_an_installer_is_not_a_program_that_lives_there(string program, string library, bool allowed)
    {
        _h.AddAll(program, library, "a.png", "b.png", "c.pdf", "d.pdf");

        var plan = await _h.Plan();

        Assert.Equal(allowed, plan.Refusal is null);
        Assert.Equal(allowed, plan.Items.Count > 0);
    }

    [Fact]
    public async Task A_program_in_the_downloads_folder_does_not_lock_the_folders_in_it()
    {
        _h.AddAll("Spil.exe", "motor.dll", @"Ferie\a.png", @"Ferie\b.png", @"Ferie\c.pdf", @"Ferie\d.pdf");

        Assert.Null((await _h.Service.PlanAsync(Path.Combine(_h.Root, "Ferie"), false, TestContext.Current.CancellationToken)).Refusal);
    }

    [Fact]
    public void A_protected_place_that_is_itself_a_link_is_known_by_both_names()
    {
        var real = _h.Temp.Combine("flyttet");
        var link = _h.Junction("Programmer", real);
        var guard = new TidyGuard(new ProtectedPlaces([new(link, "programmer")], [new(_h.Temp.Path, "")], []));

        Assert.NotNull(guard.Refuse(link));
        Assert.NotNull(guard.Refuse(Path.Combine(real, "spil")));
        Assert.Null(guard.Refuse(_h.Temp.Combine("andet")));
    }

    [Fact]
    public async Task What_is_refused_as_a_plan_is_refused_when_carried_out_too()
    {
        var file = Path.Combine(_h.Paths.Root, "indeks.db");
        await File.WriteAllTextAsync(file, "x", TestContext.Current.CancellationToken);

        var outcome = await _h.Service.ExecuteAsync(
            _h.Paths.Root, [new(file, Model.TidyAction.Move, "Mappe", "", true)], null, TestContext.Current.CancellationToken);

        Assert.Equal(0, outcome.Moved);
        Assert.Single(outcome.Failures);
        Assert.True(File.Exists(file));
        Assert.Empty(_h.Service.History());
    }
}
