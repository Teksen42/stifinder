using System.ComponentModel;
using Stifinder.Core.Windows;

namespace Stifinder.Core.Tests.Windows;

public sealed class ShellActionsTests : IDisposable
{
    private const string Terminal = @"C:\Users\test\AppData\Local\Microsoft\WindowsApps\wt.exe";
    private readonly TempFolder _temp = new();
    private readonly FakeStarter _starter = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly string _windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void Open_leaves_it_to_windows_to_pick_the_program()
    {
        var file = _temp.Write("min kontrakt.pdf");

        Create().Open(file);

        Assert.True(_starter.Only.UseShellExecute);
        Assert.Equal(file, _starter.Only.FileName);
        Assert.Equal(_temp.Path, _starter.Only.WorkingDirectory);
    }

    [Fact]
    public void Open_asks_before_it_runs_a_program_that_looks_like_a_document()
    {
        var file = _temp.Write("Kontrakt Novafikt.pdf.exe");
        var turned = _temp.Write("faktura\u202Efdp.cmd");

        Create().Open(file);
        Create().Open(turned);

        Assert.Empty(_starter.Started); // the user said no
        Assert.Equal(["Kontrakt Novafikt.pdf.exe", "fakturafdp.cmd"], _dialogs.AskedAbout);

        _dialogs.SaysYes = true;
        Create().Open(file);

        Assert.Equal(file, _starter.Only.FileName);
    }

    [Fact]
    public void Open_does_not_ask_about_a_program_that_says_it_is_one()
    {
        Create().Open(_temp.Write("installer.exe"));
        Create().Open(_temp.Write("genvej.lnk"));

        Assert.Equal(2, _starter.Started.Count);
        Assert.Empty(_dialogs.AskedAbout);
    }

    [Fact]
    public void Open_asks_which_program_when_there_is_none_for_the_file()
    {
        var file = _temp.Write("a.ukendt");
        _starter.Failure = new Win32Exception(1155);

        Create().Open(file);

        Assert.Equal([file], _dialogs.OpenedWith);
    }

    [Fact]
    public void Open_is_quiet_when_the_user_says_no_to_windows()
    {
        _starter.Failure = new Win32Exception(1223);

        Create().Open(_temp.Write("installer.exe"));

        Assert.Empty(_dialogs.OpenedWith);
    }

    [Fact]
    public void Open_explains_other_errors_and_files_that_are_gone()
    {
        _starter.Failure = new Win32Exception(5);

        Assert.StartsWith("\"a.pdf\" kunne ikke åbnes", Message(() => Create().Open(_temp.Write("a.pdf"))), StringComparison.Ordinal);
        Assert.Equal("\"væk.pdf\" findes ikke længere.", Message(() => Create().Open(_temp.Combine("væk.pdf"))));
    }

    [Fact]
    public void Open_with_and_properties_are_windows_own_dialogs()
    {
        var file = _temp.Write("a.txt");

        Create().OpenWith(file);
        Create().ShowProperties(file, 42);

        Assert.Equal([file], _dialogs.OpenedWith);
        Assert.Equal([(file, (IntPtr)42)], _dialogs.Properties);
        Assert.Empty(_starter.Started);
    }

    /// <summary>Explorer reads a comma as the end of the path unless the path has quotes of its own.</summary>
    [Fact]
    public void Show_in_explorer_survives_spaces_and_commas()
    {
        var file = _temp.Write("en, to; æøå (2).txt");

        Create().ShowInExplorer(file);

        Assert.Equal(Path.Combine(_windows, "explorer.exe"), _starter.Only.FileName);
        Assert.Equal($"/select,\"{file}\"", _starter.Only.Arguments);
        Assert.False(_starter.Only.UseShellExecute);
    }

    [Fact]
    public void Show_in_explorer_opens_a_drive_since_there_is_nothing_to_select_it_in()
    {
        var root = Path.GetPathRoot(_temp.Path)!;

        Create().ShowInExplorer(root);

        Assert.Equal([root], _starter.Only.ArgumentList);
    }

    [Fact]
    public void The_terminal_opens_in_the_folder()
    {
        Create(Terminal).OpenTerminal(_temp.Path);

        Assert.Equal(Terminal, _starter.Only.FileName);
        Assert.Equal(["-d", _temp.Path], _starter.Only.ArgumentList);
    }

    /// <summary>Windows Terminal reads a semicolon as the start of the next command.</summary>
    [Fact]
    public void A_semicolon_in_the_name_does_not_become_a_command()
    {
        var folder = Directory.CreateDirectory(_temp.Combine("a;calc")).FullName;

        Create(Terminal).OpenTerminal(folder);

        Assert.Equal(["-d", folder.Replace(";", @"\;", StringComparison.Ordinal)], _starter.Only.ArgumentList);
    }

    [Fact]
    public void Without_windows_terminal_it_is_powershell()
    {
        Create().OpenTerminal(_temp.Path);

        Assert.EndsWith(@"\WindowsPowerShell\v1.0\powershell.exe", _starter.Only.FileName, StringComparison.OrdinalIgnoreCase);
        Assert.True(File.Exists(_starter.Only.FileName));
        Assert.Equal(_temp.Path, _starter.Only.WorkingDirectory);
        Assert.Equal(["-NoExit"], _starter.Only.ArgumentList);
    }

    [Fact]
    public void Powershell_takes_over_when_windows_terminal_will_not_start()
    {
        _starter.FailOnce = new Win32Exception(5);

        Create(Terminal).OpenTerminal(_temp.Path);

        Assert.EndsWith("powershell.exe", _starter.Only.FileName, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void A_terminal_for_a_file_opens_in_its_folder()
    {
        Create(Terminal).OpenTerminal(_temp.Write(@"under\a.txt"));

        Assert.Equal(["-d", _temp.Combine("under")], _starter.Only.ArgumentList);
    }

    /// <summary>Names made to become something else than a name on the way to another program.</summary>
    private static readonly string[] HostileNames =
    [
        "%USERPROFILE% & calc ^ x",
        "-rf --help",
        "--goto",
        "a;b; calc",
        "$(calc) `calc` 'x'",
        "{0} {{1}}",
        "a,b",
        "to  mellemrum ",
        "æøå 😀",
        new string('n', 200),
    ];

    [Fact]
    public void Names_with_signs_in_them_reach_the_terminal_and_explorer_as_one_piece()
    {
        foreach (var name in HostileNames)
        {
            var folder = _temp.Combine(name.TrimEnd());
            Directory.CreateDirectory(folder);
            var file = Path.Combine(folder, "fil.txt");
            File.WriteAllText(file, "");
            _starter.Started.Clear();

            Create(Terminal).OpenTerminal(folder);
            Create().OpenTerminal(folder);
            Create().ShowInExplorer(file);

            Assert.Equal(["-d", folder.Replace(";", @"\;", StringComparison.Ordinal)], _starter.Started[0].ArgumentList);
            Assert.Empty(_starter.Started[0].Arguments);
            Assert.Equal(folder, _starter.Started[1].WorkingDirectory);
            Assert.Equal(["-NoExit"], _starter.Started[1].ArgumentList);
            Assert.Equal(["explorer.exe", "/select," + file], CommandLine.Split("explorer.exe " + _starter.Started[2].Arguments));
            Assert.All(_starter.Started, info => Assert.False(info.UseShellExecute));
            Assert.All(_starter.Started, info => Assert.True(Path.IsPathFullyQualified(info.FileName)));
        }
    }

    [Fact]
    public void A_list_of_arguments_arrives_at_a_real_program_as_it_was_written()
    {
        // The promise that a name can never become an option or a command rests on this: what is put in the list is
        // what the other program gets. Tried here with a real program, Windows PowerShell, that writes down what it got.
        var script = _temp.Write("skriv.ps1", "[IO.File]::WriteAllLines($args[0], [string[]]($args | Select-Object -Skip 1), [Text.UTF8Encoding]::new($false))");
        var answer = _temp.Combine("svar.txt");
        string[] sent = [.. HostileNames.Select(name => _temp.Combine(name)), _temp.Combine(@"mappe med mellemrum") + @"\", @"C:\"];
        var info = new System.Diagnostics.ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"))
        {
            CreateNoWindow = true,
            UseShellExecute = false,
        };
        foreach (var argument in (string[])["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", script, answer, .. sent])
        {
            info.ArgumentList.Add(argument);
        }

        using (var process = System.Diagnostics.Process.Start(info)!)
        {
            Assert.True(process.WaitForExit(TimeSpan.FromSeconds(60)));
        }

        Assert.Equal(sent, File.ReadAllLines(answer));
    }

    private static string Message(Action action) => Assert.ThrowsAny<IOException>(action).Message;

    private ShellActions Create(string? terminal = null) => new(_starter, _dialogs, terminal);

    private sealed class FakeDialogs : IShellDialogs
    {
        public List<string> OpenedWith { get; } = [];

        public List<(string Path, IntPtr Owner)> Properties { get; } = [];

        public void OpenWith(string path) => OpenedWith.Add(path);

        public void ShowProperties(string path, IntPtr owner) => Properties.Add((path, owner));

        public List<string> AskedAbout { get; } = [];

        public bool SaysYes { get; set; }

        public bool ConfirmRunning(string name)
        {
            AskedAbout.Add(name);
            return SaysYes;
        }
    }
}
