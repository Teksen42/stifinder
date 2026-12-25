using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using Stifinder.Core.Windows;

namespace Stifinder.Core.Tests.Windows;

/// <summary>Reads the scripts and runs them with -Proev, which only tells what would happen.</summary>
public sealed class InstallerScriptTests : IDisposable
{
    private static readonly string Root = FindRoot();
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    [Theory]
    [InlineData("faelles.ps1")]
    [InlineData("installer.ps1")]
    [InlineData("afinstaller.ps1")]
    public void The_scripts_have_the_mark_that_makes_powershell_read_danish_letters(string script)
    {
        Assert.Equal([0xEF, 0xBB, 0xBF], File.ReadAllBytes(Path.Combine(Root, "installer", script)).Take(3));
    }

    /// <summary>cmd.exe reads the files in an old code page, so they must stick to plain letters.</summary>
    [Theory]
    [InlineData("Installer.cmd")]
    [InlineData("Afinstaller.cmd")]
    public void The_files_to_double_click_are_plain_ascii(string file)
    {
        Assert.All(File.ReadAllBytes(Path.Combine(Root, file)), letter => Assert.InRange(letter, 0, 127));
    }

    /// <summary>The uninstaller cleans up by itself when the program is gone, and then needs the same names.</summary>
    [Fact]
    public void The_uninstaller_knows_the_names_the_program_uses()
    {
        var script = File.ReadAllText(Path.Combine(Root, "installer", "faelles.ps1"));

        Assert.Contains("$MenuSteder = " + Quoted(ShellMenu.Places), script, StringComparison.Ordinal);
        Assert.Contains("$MenuNavne = " + Quoted(ShellMenu.Verbs), script, StringComparison.Ordinal);

        static string Quoted(string[] names) => string.Join(", ", names.Select(name => $"'{name}'"));
    }

    [Fact]
    public async Task A_dry_run_of_the_installer_tells_every_step_and_does_nothing()
    {
        var target = _temp.Combine("Åse & Co");

        var (code, output) = await Run("installer.ps1", "-Proev", "-Maalmappe", target);

        Assert.Equal(0, code);
        Assert.Contains($"[prøve] Ville nu: lægge programmet i {target}", output, StringComparison.Ordinal);
        Assert.Contains("genvej i Start-menuen", output, StringComparison.Ordinal);
        Assert.Contains("højreklikmenuen", output, StringComparison.Ordinal);
        Assert.Contains("Intet er ændret.", output, StringComparison.Ordinal);
        Assert.Empty(Directory.GetFileSystemEntries(_temp.Path));
    }

    [Fact]
    public async Task A_dry_run_of_the_uninstaller_does_nothing()
    {
        var program = _temp.Write(@"Stifinder\Stifinder.exe");

        var (code, output) = await Run("afinstaller.ps1", "-Proev", "-Maalmappe", _temp.Combine("Stifinder"));

        Assert.Equal(0, code);
        Assert.Contains($"[prøve] Ville nu: fjerne programmet i {_temp.Combine("Stifinder")}", output, StringComparison.Ordinal);
        Assert.True(File.Exists(program));
    }

    [Fact]
    public async Task A_folder_with_something_else_in_it_is_never_used()
    {
        _temp.Write(@"billeder\ferie.jpg");

        var (code, output) = await Run("installer.ps1", "-Proev", "-Maalmappe", _temp.Combine("billeder"));

        Assert.Equal(1, code);
        Assert.Contains("er i brug af noget andet end Stifinder", output, StringComparison.Ordinal);
    }

    private static async Task<(int Code, string Output)> Run(string script, params string[] arguments)
    {
        // The console code page decides how PowerShell writes to us, so it is told to write UTF-8.
        var path = Path.Combine(Root, "installer", script).Replace("'", "''", StringComparison.Ordinal);
        var given = string.Join(' ', arguments.Select(argument => argument.StartsWith('-') ? argument : $"'{argument}'"));
        var command = $"[Console]::OutputEncoding = [Text.Encoding]::UTF8; & '{path}' {given}; exit $LASTEXITCODE";
        var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"))
        {
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardInput = true,
            StandardOutputEncoding = Encoding.UTF8,
            ArgumentList = { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-Command", command },
        };
        using var process = Process.Start(info)!;
        process.StandardInput.Close();
        var output = await process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);
        return (process.ExitCode, output);
    }

    private static string FindRoot([CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", ".."));
}
