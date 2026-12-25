using System.ComponentModel;
using Stifinder.Core.Model;
using Stifinder.Core.Windows;

namespace Stifinder.Core.Tests.Windows;

public sealed class EditorsTests : IDisposable
{
    private const string AppPaths = @"Software\Microsoft\Windows\CurrentVersion\App Paths\";
    private const string Uninstall = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\";
    private readonly TempFolder _temp = new();
    private readonly TestRegistry _user = new();
    private readonly TestRegistry _machine = new();
    private readonly FakeStarter _starter = new();
    private readonly List<string> _path = [];
    private string? _claudePackage;
    private string? _terminal;
    private DateTime _now = new(2026, 12, 25, 12, 0, 0, DateTimeKind.Utc);

    public void Dispose()
    {
        _temp.Dispose();
        _user.Dispose();
        _machine.Dispose();
    }

    [Fact]
    public void Nothing_installed_gives_an_empty_list()
    {
        Assert.Empty(Create().Installed);
    }

    [Fact]
    public void Finds_vs_code_for_the_user_before_the_one_for_everybody()
    {
        var everybody = _temp.Write(@"ProgramFiles\Microsoft VS Code\Code.exe");
        Assert.Equal(everybody, Path(IEditors.VsCode));

        var user = _temp.Write(@"Local\Programs\Microsoft VS Code\Code.exe");
        Assert.Equal(user, Path(IEditors.VsCode));
    }

    [Fact]
    public void Finds_vs_code_through_app_paths()
    {
        var code = _temp.Write(@"Andet sted\Code.exe");
        _user.Set(AppPaths + "Code.exe", null, $"\"{code}\"");

        Assert.Equal(code, Path(IEditors.VsCode));
    }

    [Fact]
    public void Finds_vs_code_through_the_list_of_installed_programs()
    {
        var code = _temp.Write(@"D-drevet\VS Code\Code.exe");
        _machine.Set(Uninstall + "{1}_is1", "DisplayName", "Microsoft Visual Studio Installer");
        _machine.Set(Uninstall + "{2}_is1", "DisplayName", "Microsoft Visual Studio Code");
        _machine.Set(Uninstall + "{2}_is1", "InstallLocation", _temp.Combine("D-drevet") + @"\VS Code\");

        Assert.Equal(code, Path(IEditors.VsCode));
    }

    /// <summary>PATH has the bin folder with code.cmd, and the program is one folder up.</summary>
    [Fact]
    public void Finds_vs_code_through_path_as_the_last_resort()
    {
        var code = _temp.Write(@"Bærbar\Code.exe");
        _temp.Write(@"Bærbar\bin\code.cmd");
        _path.AddRange(["", "  ", "ugyldig\0sti", _temp.Combine(@"Bærbar\bin")]);

        Assert.Equal(code, Path(IEditors.VsCode));
    }

    [Fact]
    public void Registry_entries_that_point_at_nothing_are_skipped()
    {
        _user.Set(AppPaths + "Code.exe", null, _temp.Combine("væk.exe"));
        _user.Set(Uninstall + "x", "DisplayName", "IntelliJ IDEA 2026.1");
        _user.Set(Uninstall + "x", "InstallLocation", _temp.Combine("væk"));

        Assert.Empty(Create().Installed);
    }

    [Fact]
    public void The_newest_intellij_wins_by_number_and_not_by_letters()
    {
        _temp.Write(@"ProgramFiles\JetBrains\IntelliJ IDEA 2026.2.2\bin\idea64.exe");
        var newest = _temp.Write(@"ProgramFiles\JetBrains\IntelliJ IDEA 2026.10\bin\idea64.exe");
        _temp.Write(@"ProgramFiles\JetBrains\IntelliJ IDEA 2026.9.1\bin\idea64.exe");
        _temp.Write(@"ProgramFiles\JetBrains\PyCharm 2027.1\bin\pycharm64.exe");

        Assert.Equal(newest, Path(IEditors.IntelliJ));
    }

    [Fact]
    public void The_version_in_product_info_beats_the_folder_name()
    {
        _temp.Write(@"ProgramFiles\JetBrains\IntelliJ IDEA 2026.2.2\bin\idea64.exe");
        var toolbox = _temp.Write(@"Local\Programs\IntelliJ IDEA Ultimate\bin\idea64.exe");
        _temp.Write(@"Local\Programs\IntelliJ IDEA Ultimate\product-info.json", """{ "name": "IntelliJ IDEA", "version": "2026.3" }""");
        _temp.Write(@"Local\Programs\IntelliJ IDEA Community Edition\bin\idea64.exe");
        _temp.Write(@"Local\Programs\IntelliJ IDEA Community Edition\product-info.json", "{ ødelagt");

        Assert.Equal(toolbox, Path(IEditors.IntelliJ));
    }

    [Theory]
    [InlineData("IDEA-U")]
    [InlineData("IDEA-C")]
    [InlineData("intellij-idea-ultimate")]
    public void Finds_intellij_in_the_old_toolbox_folders_by_build_number(string name)
    {
        _temp.Write(@"ProgramFiles\JetBrains\IntelliJ IDEA 2025.3\bin\idea64.exe");
        _temp.Write($@"Local\JetBrains\Toolbox\apps\{name}\ch-0\261.999.1\bin\idea64.exe");
        var newest = _temp.Write($@"Local\JetBrains\Toolbox\apps\{name}\ch-0\262.10315.125\bin\idea64.exe");

        Assert.Equal(newest, Path(IEditors.IntelliJ));
    }

    [Fact]
    public void Finds_intellij_through_the_list_of_installed_programs()
    {
        var idea = _temp.Write(@"Værktøj\idea\bin\idea64.exe");
        _machine.Set(Uninstall + "IntelliJ IDEA 2026.2.2", "DisplayName", "IntelliJ IDEA 2026.2.2");
        _machine.Set(Uninstall + "IntelliJ IDEA 2026.2.2", "InstallLocation", _temp.Combine(@"Værktøj\idea"));

        Assert.Equal(idea, Path(IEditors.IntelliJ));
    }

    [Fact]
    public void Vs_code_is_listed_first_with_the_names_used_in_the_menu()
    {
        AddBoth();

        Assert.Equal([(IEditors.VsCode, "VS Code"), (IEditors.IntelliJ, "IntelliJ")], Create().Installed.Select(editor => (editor.Id, editor.Name)));
    }

    /// <summary>IntelliJ's folder is named after its version, so every update moves it.</summary>
    [Fact]
    public void Looks_again_when_the_editor_has_moved()
    {
        var old = _temp.Write(@"ProgramFiles\JetBrains\IntelliJ IDEA 2026.2.2\bin\idea64.exe");
        var editors = Create();
        Assert.Equal(old, Assert.Single(editors.Installed).ExecutablePath);

        Directory.Move(_temp.Combine(@"ProgramFiles\JetBrains\IntelliJ IDEA 2026.2.2"), _temp.Combine(@"ProgramFiles\JetBrains\IntelliJ IDEA 2026.3"));
        editors.Open(IEditors.IntelliJ, _temp.Path);

        Assert.Equal(_temp.Combine(@"ProgramFiles\JetBrains\IntelliJ IDEA 2026.3\bin\idea64.exe"), _starter.Only.FileName);
    }

    [Fact]
    public void A_newly_installed_editor_turns_up_after_a_minute()
    {
        var editors = Create();
        Assert.Empty(editors.Installed);
        AddBoth();
        Assert.Empty(editors.Installed);

        _now += TimeSpan.FromMinutes(1.1);

        Assert.Equal(2, editors.Installed.Count);
    }

    [Fact]
    public void An_editor_installed_a_moment_ago_can_be_opened_at_once()
    {
        var editors = Create();
        Assert.Empty(editors.Installed);
        AddBoth();

        editors.Open(IEditors.VsCode, _temp.Path);

        Assert.Single(_starter.Started);
    }

    [Fact]
    public void A_folder_opens_as_it_is_even_inside_a_project()
    {
        AddBoth();
        _temp.Write(@"projekt\.git\HEAD");
        _temp.Write(@"projekt\src\a.cs");
        var folder = _temp.Combine(@"projekt\src");

        Create().Open(IEditors.VsCode, folder);

        Assert.Equal(_temp.Combine(@"Local\Programs\Microsoft VS Code\Code.exe"), _starter.Only.FileName);
        Assert.Equal([folder], _starter.Only.ArgumentList);
        Assert.False(_starter.Only.UseShellExecute);
        Assert.Empty(_starter.Only.Arguments);
    }

    [Fact]
    public void A_file_in_a_project_opens_the_project_and_then_the_file()
    {
        AddBoth();
        _temp.Write(@"mit projekt\pom.xml");
        var file = _temp.Write(@"mit projekt\src\main\Åben, fil.java");
        var root = _temp.Combine("mit projekt");
        var editors = Create();

        editors.Open(IEditors.VsCode, file);
        editors.Open(IEditors.IntelliJ, file);

        Assert.Equal([root, "--goto", file], _starter.Started[0].ArgumentList);

        // --line makes IntelliJ open the file as a file. Without it, a pom.xml would be opened as a project.
        Assert.Equal([root, "--line", "1", file], _starter.Started[1].ArgumentList);
    }

    [Fact]
    public void A_file_outside_a_project_opens_alone()
    {
        AddBoth();
        var file = _temp.Write(@"Hjem\Skrivebord\noter.txt");

        Create().Open(IEditors.VsCode, file);

        Assert.Equal([file], _starter.Only.ArgumentList);
    }

    /// <summary>A stray .git on the desktop must not open the whole desktop.</summary>
    [Theory]
    [InlineData(@"Hjem\.git\HEAD", @"Hjem\Skrivebord\noter\a.txt")]
    [InlineData(@"Hjem\Skrivebord\package.json", @"Hjem\Skrivebord\noter\a.txt")]
    public void The_users_own_folders_are_never_a_project(string marker, string relative)
    {
        AddBoth();
        _temp.Write(marker);
        var file = _temp.Write(relative);

        Create().Open(IEditors.IntelliJ, file);

        Assert.Equal([file], _starter.Only.ArgumentList);
    }

    [Theory]
    [InlineData(".git")]
    [InlineData(".idea/workspace.xml")]
    [InlineData("pom.xml")]
    [InlineData("build.gradle")]
    [InlineData("build.gradle.kts")]
    [InlineData("settings.gradle")]
    [InlineData("Noget.sln")]
    [InlineData("Noget.slnx")]
    [InlineData("package.json")]
    [InlineData("pyproject.toml")]
    public void All_kinds_of_projects_are_recognized(string marker)
    {
        AddBoth();
        _temp.Write(@"Hjem\p\" + marker);
        var file = _temp.Write(@"Hjem\p\dyb\mappe\a.txt");

        Create().Open(IEditors.VsCode, file);

        Assert.Equal(_temp.Combine(@"Hjem\p"), _starter.Only.ArgumentList[0]);
    }

    [Fact]
    public void The_nearest_project_wins()
    {
        AddBoth();
        _temp.Write(@"stort\.git\HEAD");
        _temp.Write(@"stort\web\package.json");
        var file = _temp.Write(@"stort\web\src\a.ts");

        Create().Open(IEditors.VsCode, file);

        Assert.Equal(_temp.Combine(@"stort\web"), _starter.Only.ArgumentList[0]);
    }

    [Fact]
    public void A_missing_editor_is_explained_in_danish()
    {
        var error = Assert.Throws<InvalidOperationException>(() => Create().Open(IEditors.IntelliJ, _temp.Path));
        Assert.Equal("IntelliJ er ikke installeret på denne computer, eller også ligger det et sted, Stifinder ikke kender.", error.Message);

        error = Assert.Throws<InvalidOperationException>(() => Create().Open("notepad", _temp.Path));
        Assert.Equal("Stifinder kender ikke programmet \"notepad\".", error.Message);
    }

    [Fact]
    public void A_path_that_is_gone_is_explained_and_nothing_is_started()
    {
        AddBoth();

        var error = Assert.Throws<FileNotFoundException>(() => Create().Open(IEditors.VsCode, _temp.Combine("væk.cs")));

        Assert.Contains("findes ikke længere", error.Message, StringComparison.Ordinal);
        Assert.Empty(_starter.Started);
    }

    [Fact]
    public void An_editor_that_will_not_start_is_explained()
    {
        AddBoth();
        _starter.Failure = new Win32Exception(5);

        var error = Assert.Throws<InvalidOperationException>(() => Create().Open(IEditors.VsCode, _temp.Path));

        Assert.StartsWith("VS Code kunne ikke startes", error.Message, StringComparison.Ordinal);
    }

    /// <summary>The app is a package, and every update gives it another folder.</summary>
    [Fact]
    public void Finds_the_claude_app_where_windows_has_put_it_now()
    {
        var old = _temp.Write(@"WindowsApps\Claude_20.1\app\claude.exe");
        _claudePackage = _temp.Combine(@"WindowsApps\Claude_20.1");
        var editors = Create();
        Assert.Equal((IEditors.ClaudeApp, "Claude Code", old), Only(editors));

        Directory.Move(_temp.Combine(@"WindowsApps\Claude_20.1"), _temp.Combine(@"WindowsApps\Claude_20.2"));
        _claudePackage = _temp.Combine(@"WindowsApps\Claude_20.2");
        Assert.Equal(_temp.Combine(@"WindowsApps\Claude_20.2\app\claude.exe"), Only(editors).Path);

        static (string Id, string Name, string Path) Only(Editors editors)
        {
            var editor = Assert.Single(editors.Installed);
            return (editor.Id, editor.Name, editor.ExecutablePath);
        }
    }

    [Fact]
    public void Finds_an_older_claude_app_through_its_own_address()
    {
        var app = _temp.Write(@"Local\AnthropicClaude\claude.exe");
        _user.Set(@"Software\Classes\claude\shell\open\command", null, $"\"{app}\" \"%1\"");

        Assert.Equal(app, Path(IEditors.ClaudeApp));
    }

    /// <summary>Anybody can put a program behind an address. Only Claude is offered under that name.</summary>
    [Fact]
    public void Another_program_behind_the_address_is_not_claude()
    {
        var other = _temp.Write(@"Local\Andet\andet.exe");
        _user.Set(@"Software\Classes\claude\shell\open\command", null, $"\"{other}\" \"%1\"");

        Assert.Empty(Create().Installed);
    }

    [Fact]
    public void Finds_claude_for_the_terminal_in_all_the_places_it_is_installed()
    {
        _path.AddRange(["", "ugyldig\0sti", _temp.Combine("npm") + @"\", _temp.Combine("Links"), _temp.Combine(@"Microsoft\WindowsApps")]);
        _temp.Write(@"Microsoft\WindowsApps\claude.exe"); // opens the app
        Assert.Empty(Create().Installed);

        var npm = _temp.Write(@"npm\node_modules\@anthropic-ai\claude-code\bin\claude.exe");
        Assert.Equal(npm, Path(IEditors.ClaudeTerminal));

        var link = _temp.Write(@"Links\claude.exe");
        Assert.Equal(link, Path(IEditors.ClaudeTerminal));

        var own = _temp.Write(@"Hjem\.local\bin\claude.exe");
        Assert.Equal(own, Path(IEditors.ClaudeTerminal));
    }

    /// <summary>Everything in the name of the folder has to arrive as a part of the folder and not of the address.</summary>
    [Fact]
    public void The_claude_app_gets_the_folder_in_its_address()
    {
        AddClaude();
        var folder = _temp.Combine(@"Mit & dit #1 æøå? 100%25;+");
        Directory.CreateDirectory(folder.Replace("?", "", StringComparison.Ordinal));
        folder = folder.Replace("?", "", StringComparison.Ordinal);

        Create().Open(IEditors.ClaudeApp, folder);

        const string start = "claude://code/new?folder=";
        var address = _starter.Only.FileName;
        Assert.StartsWith(start, address, StringComparison.Ordinal);
        Assert.DoesNotContain(address[start.Length..], letter => letter is '&' or '#' or '?' or '+' or ';' or ' ' or '\\' or ':');
        Assert.Equal(folder, Uri.UnescapeDataString(address[start.Length..]));
        Assert.True(_starter.Only.UseShellExecute);
        Assert.Empty(_starter.Only.ArgumentList);
    }

    /// <summary>With its whole path, so a claude.exe or claude.bat that lies in the folder is never the one that runs.</summary>
    [Fact]
    public void Claude_starts_in_the_folder_in_windows_terminal()
    {
        AddClaude();
        var folder = _temp.Combine("a;b");
        Directory.CreateDirectory(folder);
        _terminal = @"C:\wt.exe";
        Environment.SetEnvironmentVariable("CLAUDECODE", "1");
        try
        {
            Create().Open(IEditors.ClaudeTerminal, folder);
        }
        finally
        {
            Environment.SetEnvironmentVariable("CLAUDECODE", null);
        }

        Assert.Equal(@"C:\wt.exe", _starter.Only.FileName);
        Assert.Equal(["-d", folder.Replace(";", @"\;", StringComparison.Ordinal), _temp.Combine(@"Hjem\.local\bin\claude.exe")], _starter.Only.ArgumentList);
        Assert.False(_starter.Only.UseShellExecute);
        Assert.False(_starter.Only.Environment.ContainsKey("CLAUDECODE"));
    }

    [Fact]
    public void Claude_gets_a_window_of_its_own_without_windows_terminal()
    {
        AddClaude();

        Create().Open(IEditors.ClaudeTerminal, _temp.Path);

        Assert.Equal(_temp.Combine(@"Hjem\.local\bin\claude.exe"), _starter.Only.FileName);
        Assert.Equal(_temp.Path, _starter.Only.WorkingDirectory);
        Assert.Empty(_starter.Only.ArgumentList);
    }

    [Fact]
    public void Claude_gets_the_project_a_file_belongs_to_or_the_folder_it_is_in()
    {
        AddClaude();
        _temp.Write(@"projekt\.git\HEAD");
        var editors = Create();

        editors.Open(IEditors.ClaudeTerminal, _temp.Write(@"projekt\src\a.cs"));
        editors.Open(IEditors.ClaudeTerminal, _temp.Write(@"Hjem\Skrivebord\noter.txt"));

        Assert.Equal([_temp.Combine("projekt"), _temp.Combine(@"Hjem\Skrivebord")], _starter.Started.Select(info => info.WorkingDirectory));
        Assert.Throws<FileNotFoundException>(() => editors.Open(IEditors.ClaudeApp, _temp.Combine("væk")));
    }

    [Fact]
    public void Claude_is_only_for_folders()
    {
        AddBoth();
        AddClaude();

        Assert.Equal([false, false, true, true], Create().Installed.Select(editor => editor.WantsFolder));
    }

    private void AddClaude()
    {
        _temp.Write(@"Claude\app\claude.exe");
        _claudePackage = _temp.Combine("Claude");
        _temp.Write(@"Hjem\.local\bin\claude.exe");
    }

    private void AddBoth()
    {
        _temp.Write(@"Local\Programs\Microsoft VS Code\Code.exe");
        _temp.Write(@"ProgramFiles\JetBrains\IntelliJ IDEA 2026.2.2\bin\idea64.exe");
    }

    private string Path(string id) => Create().Installed.Single(editor => editor.Id == id).ExecutablePath;

    private Editors Create() => new(
        new EditorPlaces(_temp.Combine("Local"), [_temp.Combine("ProgramFiles")], [_user.Root, _machine.Root], _path)
        {
            Home = _temp.Combine("Hjem"),
            ClaudePackage = () => _claudePackage,
            Terminal = _terminal,
        },
        [_temp.Combine("Hjem"), _temp.Combine(@"Hjem\Skrivebord")],
        _starter,
        () => _now);
}
