using Stifinder.Core.Model;
using Stifinder.Core.Windows;

namespace Stifinder.Core.Tests.Windows;

public sealed class ShellMenuTests : IDisposable
{
    private const string Classes = @"Software\Classes\";
    private const string Exe = @"C:\Users\Åse Bæk\AppData\Local\Programs\Stifinder\Stifinder.exe";
    private const string Code = @"C:\Programmer\Microsoft VS Code\Code.exe";
    private const string Idea = @"C:\Program Files\JetBrains\IntelliJ IDEA 2026.2.2\bin\idea64.exe";
    private const string Claude = @"C:\Program Files\WindowsApps\Claude_20.1\app\claude.exe";
    private const string ClaudeCli = @"C:\Users\Åse Bæk\.local\bin\claude.exe";
    private const string ClassicKey = Classes + @"CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}";

    // The menu Windows 11 got with the update in November 2026.
    private const string NewerClassicKey = Classes + @"CLSID\{51668040-5e31-4023-bbe3-149163bd80f1}";
    private const string CodeKey = Classes + "VSCodeContextMenu";
    private static readonly string[] Places = [@"Directory\shell", @"Directory\Background\shell", @"Drive\shell", @"*\shell"];
    private readonly TestRegistry _registry = new();
    private readonly FakeEditors _editors = new();
    private readonly ShellMenu _menu;
    private int _notified;

    public ShellMenuTests() => _menu = new ShellMenu(_registry.Root, _editors, () => _notified++);

    public void Dispose() => _registry.Dispose();

    [Fact]
    public void Both_editors_are_direct_entries_everywhere()
    {
        _menu.Install(Exe);

        foreach (var place in Places)
        {
            var titles = Titles(place);
            Assert.Equal(["Åbn i VS Code", "Åbn i IntelliJ"], titles.Take(2));
        }

        Assert.True(_menu.IsInstalled);
        Assert.Equal(1, _notified);
    }

    [Fact]
    public void Folders_also_get_show_and_tidy()
    {
        _menu.Install(Exe);

        Assert.Equal(["Åbn i VS Code", "Åbn i IntelliJ", "Vis i programmet Stifinder", "Ryd op her"], Titles(@"Directory\shell"));
        Assert.Equal(["Åbn i VS Code", "Åbn i IntelliJ", "Vis i programmet Stifinder", "Ryd op her"], Titles(@"Directory\Background\shell"));
        Assert.Equal(["Åbn i VS Code", "Åbn i IntelliJ", "Vis i programmet Stifinder"], Titles(@"Drive\shell"));
        Assert.Equal(["Åbn i VS Code", "Åbn i IntelliJ"], Titles(@"*\shell"));
    }

    [Fact]
    public void Claude_is_for_folders_and_comes_after_the_editors()
    {
        _editors.Installed = [.. _editors.Installed, new(IEditors.ClaudeApp, "Claude Code", Claude), new(IEditors.ClaudeTerminal, "Claude Code (terminal)", ClaudeCli)];

        _menu.Install(Exe);

        string[] all = ["Åbn i VS Code", "Åbn i IntelliJ", "Åbn i Claude Code", "Åbn i Claude Code (terminal)", "Vis i programmet Stifinder", "Ryd op her"];
        Assert.Equal(all, Titles(@"Directory\shell"));
        Assert.Equal(all, Titles(@"Directory\Background\shell"));
        Assert.Equal(["Åbn i VS Code", "Åbn i IntelliJ", "Vis i programmet Stifinder"], Titles(@"Drive\shell"));
        Assert.Equal(["Åbn i VS Code", "Åbn i IntelliJ"], Titles(@"*\shell"));
        Assert.Equal($"\"{Exe}\" --editor claude \"%V\"", Command(@"Directory\shell", "Åbn i Claude Code"));
        Assert.Equal($"\"{Exe}\" --editor claude-terminal \"%V\"", Command(@"Directory\Background\shell", "Åbn i Claude Code (terminal)"));
        Assert.Equal(ClaudeCli, Icon(@"Directory\shell", "Åbn i Claude Code (terminal)"));
        Assert.False(_menu.Refresh());

        _menu.Remove();
        Assert.All(Places, place => Assert.Empty(Titles(place)));
    }

    [Fact]
    public void The_commands_start_stifinder_so_an_editor_update_does_not_break_them()
    {
        _menu.Install(Exe);

        Assert.Equal($"\"{Exe}\" --editor vscode \"%V\"", Command(@"Directory\shell", "Åbn i VS Code"));
        Assert.Equal($"\"{Exe}\" --editor intellij \"%V\"", Command(@"Directory\Background\shell", "Åbn i IntelliJ"));
        Assert.Equal($"\"{Exe}\" --editor intellij \"%1\"", Command(@"*\shell", "Åbn i IntelliJ"));
        Assert.Equal($"\"{Exe}\" --vis \"%V\"", Command(@"Directory\shell", "Vis i programmet Stifinder"));
        Assert.Equal($"\"{Exe}\" --ryd-op \"%V\"", Command(@"Directory\shell", "Ryd op her"));
    }

    /// <summary>For the background and for a drive the folder itself is meant, not an item inside another folder.</summary>
    [Fact]
    public void Show_opens_the_folder_itself_for_a_background_and_a_drive()
    {
        _menu.Install(Exe);

        Assert.Equal($"\"{Exe}\" \"%V\"", Command(@"Directory\Background\shell", "Vis i programmet Stifinder"));
        Assert.Equal($"\"{Exe}\" \"%V\"", Command(@"Drive\shell", "Vis i programmet Stifinder"));
    }

    /// <summary>The whole way: the command in the registry, split the way Windows does it, read by the parser.</summary>
    [Theory]
    [InlineData(@"Drive\shell", @"C:\", StartMode.Editor, @"C:\")]
    [InlineData(@"Directory\Background\shell", @"C:\", StartMode.Editor, @"C:\")]
    [InlineData(@"Directory\shell", @"C:\Mine filer, 2026; æøå", StartMode.Editor, @"C:\Mine filer, 2026; æøå")]
    public void The_command_survives_windows_own_splitting(string place, string clicked, StartMode mode, string expected)
    {
        _menu.Install(Exe);
        var line = Command(place, "Åbn i VS Code").Replace("%V", clicked, StringComparison.Ordinal);

        var arguments = StartArgumentsParser.Parse([.. CommandLine.Split(line).Skip(1)]);

        Assert.Equal(new StartArguments(mode, expected, IEditors.VsCode), arguments);
    }

    [Fact]
    public void The_editors_own_icons_are_used()
    {
        _menu.Install(Exe);

        Assert.Equal(Code, Icon(@"Directory\shell", "Åbn i VS Code"));
        Assert.Equal(Idea, Icon(@"*\shell", "Åbn i IntelliJ"));
        Assert.Equal(Exe, Icon(@"Directory\shell", "Vis i programmet Stifinder"));
    }

    [Fact]
    public void An_editor_that_is_not_installed_is_left_out()
    {
        _editors.Installed = [new(IEditors.IntelliJ, "IntelliJ", Idea)];

        _menu.Install(Exe);

        Assert.Equal(["Åbn i IntelliJ", "Vis i programmet Stifinder", "Ryd op her"], Titles(@"Directory\shell"));
    }

    [Fact]
    public void Installing_again_removes_an_editor_that_has_been_uninstalled()
    {
        _menu.Install(Exe);
        _editors.Installed = [];

        _menu.Install(Exe);

        Assert.Equal(["Vis i programmet Stifinder", "Ryd op her"], Titles(@"Directory\shell"));
        Assert.Empty(Titles(@"*\shell"));
    }

    [Fact]
    public void Remove_takes_only_our_own_entries()
    {
        const string Other = Classes + @"Directory\shell\IntelliJ IDEA";
        const string Lookalike = Classes + @"Directory\shell\StifinderFraEnAnden";
        _registry.Set(Other, null, "Open Folder as IntelliJ IDEA Project");
        _registry.Set(Lookalike, null, "Ikke vores");
        _menu.Install(Exe);

        _menu.Remove();

        Assert.False(_menu.IsInstalled);
        Assert.Equal(["IntelliJ IDEA", "StifinderFraEnAnden"], _registry.SubKeys(Classes + @"Directory\shell"));
        Assert.Equal("Open Folder as IntelliJ IDEA Project", _registry.Value(Other));
        Assert.Equal(2, _notified);
    }

    [Fact]
    public void Remove_leaves_no_empty_keys_behind()
    {
        _menu.Install(Exe);
        _menu.Remove();

        Assert.Empty(_registry.SubKeys(@"Software\Classes"));
    }

    [Fact]
    public void Remove_without_an_installation_is_harmless()
    {
        _menu.Remove();

        Assert.False(_menu.IsInstalled);
        Assert.Equal(0, _notified);
    }

    [Fact]
    public void Refresh_follows_an_editor_that_has_moved()
    {
        _menu.Install(Exe);
        var moved = Idea.Replace("2026.2.2", "2026.3", StringComparison.Ordinal);
        _editors.Installed = [new(IEditors.VsCode, "VS Code", Code), new(IEditors.IntelliJ, "IntelliJ", moved)];

        Assert.True(_menu.Refresh());

        Assert.Equal(moved, Icon(@"Directory\shell", "Åbn i IntelliJ"));
        Assert.Equal(2, _notified);
    }

    [Fact]
    public void Refresh_writes_nothing_when_nothing_has_changed_or_the_menu_is_not_installed()
    {
        Assert.False(_menu.Refresh());
        Assert.False(_menu.IsInstalled);

        _menu.Install(Exe);

        Assert.False(_menu.Refresh());
        Assert.Equal(1, _notified);
    }

    [Fact]
    public void The_classic_menu_is_an_empty_default_value_and_can_be_undone()
    {
        Assert.False(_menu.ClassicMenuEnabled);

        _menu.ClassicMenuEnabled = true;

        Assert.True(_menu.ClassicMenuEnabled);
        Assert.Equal("", _registry.Value(ClassicKey + @"\InprocServer32"));
        Assert.Equal("", _registry.Value(NewerClassicKey + @"\InprocServer32"));

        _menu.ClassicMenuEnabled = false;

        Assert.False(_menu.ClassicMenuEnabled);
        Assert.False(_registry.Exists(ClassicKey));
        Assert.Empty(_registry.SubKeys(@"Software\Classes"));
    }

    [Fact]
    public void The_classic_menu_is_only_on_when_the_value_is_empty()
    {
        _registry.Set(ClassicKey + @"\InprocServer32", null, @"C:\noget.dll");
        _menu.ClassicMenuEnabled = false;

        Assert.False(_menu.ClassicMenuEnabled);
        Assert.Equal(@"C:\noget.dll", _registry.Value(ClassicKey + @"\InprocServer32"));
    }

    /// <summary>The well-known switch from before November 2026 does nothing in a newer Windows, so it counts as off.</summary>
    [Fact]
    public void Half_a_switch_is_off_and_can_be_completed_or_removed()
    {
        _registry.Set(ClassicKey + @"\InprocServer32", null, "");
        Assert.False(_menu.ClassicMenuEnabled);

        _menu.ClassicMenuEnabled = true;
        Assert.True(_menu.ClassicMenuEnabled);

        _registry.Root.DeleteSubKeyTree(NewerClassicKey);
        _menu.ClassicMenuEnabled = false;
        Assert.Empty(_registry.SubKeys(@"Software\Classes"));
    }

    [Fact]
    public void The_menu_and_the_classic_switch_do_not_disturb_each_other()
    {
        _menu.ClassicMenuEnabled = true;
        _menu.Install(Exe);
        _menu.Remove();

        Assert.True(_menu.ClassicMenuEnabled);
    }

    /// <summary>
    /// VS Code brings its own entry for the first menu in Windows 11, signed by Microsoft. It stays hidden until this key
    /// is there, and then uses the title in it.
    /// </summary>
    [Fact]
    public void Vs_codes_own_entry_in_the_first_menu_is_switched_on_and_off_again()
    {
        _menu.Install(Exe);
        Assert.Equal("Åbn i VS Code", _registry.Value(CodeKey, "Title"));

        _menu.Install(Exe);
        _menu.Remove();
        Assert.False(_registry.Exists(CodeKey));
    }

    [Fact]
    public void Vs_codes_own_entry_is_left_alone_when_the_user_has_switched_it_on()
    {
        _registry.Set(CodeKey, "Title", "Open w&ith Code");

        _menu.Install(Exe);
        _menu.Remove();

        Assert.Equal("Open w&ith Code", _registry.Value(CodeKey, "Title"));
    }

    [Fact]
    public void Vs_codes_own_entry_goes_when_vs_code_has_been_uninstalled()
    {
        _menu.Install(Exe);
        _editors.Installed = [];

        _menu.Refresh();

        Assert.False(_registry.Exists(CodeKey));
    }

    private string[] Titles(string place) =>
        [.. _registry.SubKeys(Classes + place).Select(verb => (string)_registry.Value($@"{Classes}{place}\{verb}")!)];

    private string Verb(string place, string title) =>
        _registry.SubKeys(Classes + place).Single(verb => title.Equals(_registry.Value($@"{Classes}{place}\{verb}")));

    private string Command(string place, string title) =>
        (string)_registry.Value($@"{Classes}{place}\{Verb(place, title)}\command")!;

    private string Icon(string place, string title) =>
        (string)_registry.Value($@"{Classes}{place}\{Verb(place, title)}", "Icon")!;

    private sealed class FakeEditors : IEditors
    {
        public IReadOnlyList<EditorInfo> Installed { get; set; } =
            [new(IEditors.VsCode, "VS Code", Code), new(IEditors.IntelliJ, "IntelliJ", Idea)];

        public void Open(string editorId, string path) => throw new NotSupportedException();
    }
}
