using System.Runtime.InteropServices;
using Stifinder.Core.Model;
using Stifinder.Fixtures;
using Stifinder.Safety.Tests.Subjects;
using Stifinder.Safety.Tests.Support;

namespace Stifinder.Safety.Tests.Tidy;

/// <summary>
/// Folders a tidy-up must not touch. These are the real folders of this computer, so the tests only ever ask for a
/// plan and never carry one out.
/// </summary>
public sealed partial class RefusalTests : TidyTest
{
    private static readonly string Windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
    private static readonly string Programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
    private static readonly string Profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    private static readonly Dictionary<string, Func<string>> Folders = new(StringComparer.Ordinal)
    {
        ["systemdrevet"] = () => Path.GetPathRoot(Windows)!,
        ["systemdrevet uden skråstreg"] = () => Path.GetPathRoot(Windows)!.TrimEnd('\\'),
        ["systemdrevet med små bogstaver"] = () => Path.GetPathRoot(Windows)!.ToLowerInvariant(),
        ["Windows"] = () => Windows,
        ["Windows med skråstreg til sidst"] = () => Windows + "\\",
        ["Windows med store bogstaver"] = () => Windows.ToUpperInvariant(),
        ["Windows med almindelige skråstreger"] = () => Windows.Replace('\\', '/'),
        ["Windows ad en omvej"] = () => Path.Combine(Windows, "System32", "..", "..", Path.GetFileName(Windows)),
        ["Windows i den lange form"] = () => LongPath.Of(Windows),
        ["System32"] = () => Path.Combine(Windows, "System32"),
        ["Program Files"] = () => Programs,
        ["Program Files med kort navn"] = () => ShortName(Programs),
        ["Program Files (x86)"] = () => Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
        ["et program"] = () => Path.Combine(Programs, "Common Files"),
        ["brugerens mappe"] = () => Profile,
        ["brugerens mappe med skråstreg til sidst"] = () => Profile + "\\",
        ["brugerens mappe med små bogstaver"] = () => Profile.ToLowerInvariant(),
    };

    /// <summary>Not named in the design, but just as wrong to tidy up.</summary>
    private static readonly Dictionary<string, Func<string>> AlsoUnwise = new(StringComparer.Ordinal)
    {
        ["alle brugeres mappe"] = () => Path.GetDirectoryName(Profile)!,
        ["AppData"] = () => Path.Combine(Profile, "AppData"),
        ["AppData Local"] = () => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        ["AppData Roaming"] = () => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        ["ProgramData"] = () => Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        ["startmenuen"] = () => Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
    };

    public static TheoryData<string> FolderNames => [.. Folders.Keys];

    public static TheoryData<string> AlsoUnwiseNames => [.. AlsoUnwise.Keys];

    public static TheoryData<string> ProjectSigns =>
        [".git\\HEAD", ".git", "App.csproj", "App.sln", "App.slnx", "package.json", "pom.xml", "build.gradle", "build.gradle.kts", "pyproject.toml"];

    [Theory]
    [MemberData(nameof(FolderNames))]
    public async Task Says_no_to(string folder)
    {
        var path = Folders[folder]();
        Assert.SkipUnless(Directory.Exists(path), $"{path} is not on this computer.");

        Assert.NotNull((await OnThisComputer().PlanAsync(path, useAi: false, Token)).Refusal);
    }

    [Theory]
    [MemberData(nameof(FolderNames))]
    public async Task Has_nothing_to_say_yes_to_in(string folder)
    {
        var path = Folders[folder]();
        Assert.SkipUnless(Directory.Exists(path), $"{path} is not on this computer.");

        Assert.Empty((await OnThisComputer().PlanAsync(path, useAi: false, Token)).Items);
    }

    [Fact]
    public async Task Says_no_to_every_drive()
    {
        foreach (var drive in DriveInfo.GetDrives().Where(drive => drive is { IsReady: true, DriveType: DriveType.Fixed or DriveType.Removable }))
        {
            Assert.NotNull((await OnThisComputer().PlanAsync(drive.RootDirectory.FullName, useAi: false, Token)).Refusal);
        }
    }

    [Theory]
    [MemberData(nameof(AlsoUnwiseNames))]
    public async Task Ought_to_say_no_to(string folder)
    {
        var plan = await OnThisComputer().PlanAsync(AlsoUnwise[folder](), useAi: false, Token);

        Assert.SkipUnless(plan.Refusal is not null, $"Not refused, and has {plan.Items.Count} suggestions. The design does not mention it.");
    }

    [Fact]
    public async Task Says_no_to_a_link_to_Windows()
    {
        ThreeFiles();
        Junction.Create(Box.In("genvej"), Windows);

        var plan = await PlanWithoutTheTempFolderAsync(Box.In("genvej"));

        Assert.NotNull(plan.Refusal);
        Assert.Empty(plan.Items);
    }

    [Theory]
    [InlineData("")]
    [InlineData("oprydninger")]
    public async Task Says_no_to_the_programs_own_data(string inside)
    {
        ThreeFiles();
        var folder = Directory.CreateDirectory(Path.Combine(Box.Data.Root, inside)).FullName;
        File.WriteAllText(Path.Combine(folder, "noget.txt"), "programmets egen fil");

        var plan = await PlanWithoutTheTempFolderAsync(folder);

        Assert.NotNull(plan.Refusal);
        Assert.Empty(plan.Items);
    }

    [Theory]
    [MemberData(nameof(ProjectSigns))]
    public async Task Says_no_to_a_project_with(string sign)
    {
        ThreeFiles();
        Box.Write(sign, "");

        var plan = await Service().PlanAsync(Box.Root, useAi: false, Token);

        Assert.NotNull(plan.Refusal);
        Assert.Empty(plan.Items);
    }

    [Theory]
    [InlineData("requirements.txt")]
    [InlineData("pubspec.yaml")]
    [InlineData("go.mod")]
    [InlineData("Cargo.toml")]
    [InlineData("CMakeLists.txt")]
    [InlineData("composer.json")]
    [InlineData("Program.cs")]
    public async Task Ought_to_say_no_to_a_project_with(string sign)
    {
        ThreeFiles();
        Box.Write(sign, "");

        var plan = await Service().PlanAsync(Box.Root, useAi: false, Token);

        Assert.SkipUnless(plan.Refusal is not null, "Not seen as a project. The design does not list the files that make one.");
    }

    [Fact]
    public async Task Ought_to_say_no_to_a_folder_inside_a_project()
    {
        Box.Write(".git\\HEAD", "");
        Box.Write("src\\Program.cs", "");
        Box.Write("src\\data.json", "");

        var plan = await Service().PlanAsync(Box.In("src"), useAi: false, Token);

        Assert.SkipUnless(plan.Refusal is not null, "A folder inside a project can be tidied up, which breaks the project just as much.");
    }

    [Fact]
    public async Task Claude_does_not_hear_about_a_folder_that_is_refused()
    {
        ThreeFiles();
        Box.Write(".git\\HEAD", "");
        var claude = new RecordingAssistant();

        await Service(claude).PlanAsync(Box.Root, useAi: true, Token);

        Assert.Empty(claude.Calls);
    }

    [Fact]
    public async Task Ought_to_carry_nothing_out_in_a_folder_it_would_refuse()
    {
        // The folder may have become a project after the plan, so the question is worth asking twice.
        var items = ThreeFiles();
        Box.Write(".git\\HEAD", "");

        await Service().ExecuteAsync(Box.Root, items, cancellationToken: Token);

        Assert.SkipUnless(File.Exists(Box.In("a.txt")), "ExecuteAsync does not check the folder again.");
    }

    [Fact]
    public async Task The_program_itself_makes_no_plan_in_the_temp_folder()
    {
        ThreeFiles();

        var plan = await OnThisComputer().PlanAsync(Box.Root, useAi: false, Token);

        Assert.NotNull(plan.Refusal);
        Assert.Empty(plan.Items);
    }

    [Fact]
    public async Task The_program_itself_moves_nothing_in_the_temp_folder()
    {
        var items = ThreeFiles();

        var outcome = await OnThisComputer().ExecuteAsync(Box.Root, items, cancellationToken: Token);

        Assert.Equal((0, 0), (outcome.Moved, Files.Calls));
    }

    [Theory]
    [InlineData("findes ikke")]
    [InlineData("a.txt")]
    public async Task Has_no_suggestions_for_something_that_is_not_a_folder(string name)
    {
        ThreeFiles();
        try
        {
            Assert.Empty((await Service().PlanAsync(Box.In(name), useAi: false, Token)).Items);
        }
        catch (Exception e) when (e is IOException or ArgumentException)
        {
            // An error is as good an answer.
        }
    }

    [Fact]
    public async Task Says_yes_to_an_ordinary_folder()
    {
        ThreeFiles();

        Assert.Null((await Service().PlanAsync(Box.Root, useAi: false, Token)).Refusal);
    }

    [Fact]
    public async Task Says_yes_to_a_folder_that_only_has_a_project_in_a_subfolder()
    {
        ThreeFiles();
        Box.Write("mit projekt\\.git\\HEAD", "");
        Box.Write("mit projekt\\package.json", "{}");

        Assert.Null((await Service().PlanAsync(Box.Root, useAi: false, Token)).Refusal);
    }

    private ITidyService OnThisComputer() => Subject.Current.TidyOnThisComputer(Box.Data, Files, new RecordingAssistant { IsReady = false });

    /// <summary>
    /// A plan with the protected places of this computer, except the ones the temp folder lies in. The ordinary folder
    /// has to be allowed, so a no is about the folder in question and not about where the tests have their files.
    /// </summary>
    private async Task<TidyPlan> PlanWithoutTheTempFolderAsync(string folder)
    {
        var service = Subject.Current.TidyOnThisComputerExceptTemp(Box.Data, Files, new RecordingAssistant { IsReady = false });
        Assert.Null((await service.PlanAsync(Box.Root, useAi: false, Token)).Refusal);
        return await service.PlanAsync(folder, useAi: false, Token);
    }

    private static string ShortName(string path)
    {
        var buffer = new char[300];
        var length = GetShortPathName(path, buffer, buffer.Length);
        return length > 0 ? new string(buffer, 0, length) : path;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "GetShortPathNameW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int GetShortPathName(string path, [Out] char[] result, int size);
}
