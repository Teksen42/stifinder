using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

namespace Stifinder.Core.Tests.Windows;

/// <summary>Runs the scripts in installer/ with the PowerShell that every Windows has.</summary>
internal static class InstallerScript
{
    public static string Root { get; } = FindRoot();

    /// <summary>The scripts are told that the program's data lies in a folder that is not there, and never see the real one.</summary>
    public static Task<(int Code, string Output)> Run(string script, params string[] arguments) =>
        RunWithData(Path.Combine(Path.GetTempPath(), "stifinder-findes-ikke"), script, arguments);

    public static async Task<(int Code, string Output)> RunWithData(string dataFolder, string script, params string[] arguments)
    {
        var given = string.Join(' ', arguments.Select(argument => argument.StartsWith('-') ? argument : Quote(argument)));
        using var process = Start($"$env:STIFINDER_DATA = {Quote(dataFolder)}; & {Quote(Path.Combine(Root, "installer", script))} {given}; exit $LASTEXITCODE");
        process.StandardInput.Close();
        var output = await process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);
        return (process.ExitCode, output);
    }

    public static string Quote(string text) => $"'{text.Replace("'", "''", StringComparison.Ordinal)}'";

    public static Process Start(string command) => Process.Start(
        new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"))
        {
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardInput = true,
            StandardOutputEncoding = Encoding.UTF8,

            // The console code page decides how PowerShell writes to us, so it is told to write UTF-8.
            ArgumentList = { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-Command", "[Console]::OutputEncoding = [Text.Encoding]::UTF8\n" + command },
        })!;

    private static string FindRoot([CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", ".."));
}

/// <summary>
/// The functions of the scripts, loaded once without running the installer or the uninstaller. PowerShell is slow to
/// start, so the tests of a class share one.
/// </summary>
public sealed class InstallerFunctions : IDisposable
{
    private const string End = "=== slut ";

    private readonly Process _process = InstallerScript.Start($$"""
        $ErrorActionPreference = 'Stop'
        $script:Proev = $false
        . {{InstallerScript.Quote(Path.Combine(InstallerScript.Root, "installer", "faelles.ps1"))}}
        foreach ($name in 'installer.ps1', 'afinstaller.ps1') {
            $tree = [Management.Automation.Language.Parser]::ParseFile((Join-Path {{InstallerScript.Quote(Path.Combine(InstallerScript.Root, "installer"))}} $name), [ref]$null, [ref]$null)
            $tree.FindAll({ param($node) $node -is [Management.Automation.Language.FunctionDefinitionAst] }, $false) | ForEach-Object { . ([scriptblock]::Create($_.Extent.Text)) }
        }
        while ($line = [Console]::In.ReadLine()) {
            $code = 0
            try { & ([scriptblock]::Create([Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($line)))) | Out-Host }
            catch { $code = 1; Write-Host "FEJL: $($_.Exception.Message)" }
            Write-Host "{{End}}$code"
        }
        """);

    /// <summary>Runs the code in a scope of its own. An error gives code 1 and the text of the error.</summary>
    public async Task<(int Code, string Output)> Run(string code)
    {
        await _process.StandardInput.WriteLineAsync(Convert.ToBase64String(Encoding.UTF8.GetBytes(code)));
        await _process.StandardInput.FlushAsync(TestContext.Current.CancellationToken);
        var output = new StringBuilder();
        while (await _process.StandardOutput.ReadLineAsync(TestContext.Current.CancellationToken) is { } line)
        {
            if (line.StartsWith(End, StringComparison.Ordinal))
            {
                return (int.Parse(line[End.Length..], CultureInfo.InvariantCulture), output.ToString());
            }

            output.AppendLine(line);
        }

        throw new InvalidOperationException("PowerShell stoppede: " + output);
    }

    public void Dispose()
    {
        _process.StandardInput.Close();
        if (!_process.WaitForExit(5000))
        {
            _process.Kill();
        }

        _process.Dispose();
    }
}
