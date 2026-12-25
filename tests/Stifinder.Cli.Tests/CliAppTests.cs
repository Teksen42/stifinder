using System.Diagnostics;
using System.Text;
using Stifinder.Core.Tests;

namespace Stifinder.Cli.Tests;

public sealed class CliAppTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly FakeServices _services;

    public CliAppTests() => _services = new FakeServices(_temp.Combine("data"));

    public void Dispose() => _temp.Dispose();

    [Fact]
    public async Task Without_a_command_the_help_is_shown_as_wrong_use()
    {
        var run = await CliRun.Of(_services);

        Assert.Equal(2, run.Code);
        Assert.Contains("ryd-op", run.Error, StringComparison.Ordinal);
        Assert.Empty(run.Out);
    }

    [Theory]
    [InlineData("hjælp")]
    [InlineData("hjaelp")]
    [InlineData("--help")]
    [InlineData("-h")]
    public async Task Help_lists_every_command(string argument)
    {
        var run = await CliRun.Of(_services, argument);

        Assert.Equal(0, run.Code);
        Assert.All(["indeks", "find", "ryd-op", "fortryd", "historik", "maal", "mcp"], name => Assert.Contains(name, run.Out, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Every_command_has_its_own_help_with_an_example()
    {
        Assert.NotEmpty(CliApp.Commands);
        foreach (var command in CliApp.Commands)
        {
            var run = await CliRun.Of(_services, command.Name, "--help");

            Assert.Equal(0, run.Code);
            Assert.Contains($"stifinder-cli {command.Name}", run.Out, StringComparison.Ordinal);
            Assert.Contains("Eksempel", run.Out, StringComparison.Ordinal);
            Assert.All(command.Options, option => Assert.Contains(option.Name, run.Out, StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task An_unknown_command_is_wrong_use()
    {
        var run = await CliRun.Of(_services, "slet-alt");

        Assert.Equal(2, run.Code);
        Assert.Contains("slet-alt", run.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_unknown_option_is_wrong_use_and_points_to_the_help()
    {
        var run = await CliRun.Of(_services, "find", "kontrakt", "--hurtigt");

        Assert.Equal(2, run.Code);
        Assert.Contains("--hurtigt", run.Error, StringComparison.Ordinal);
        Assert.Contains("find --help", run.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_error_is_one_line_without_a_stack_trace()
    {
        _services.Index.StartFails = new IOException("Databasen er låst.");

        var run = await CliRun.Of(_services, "indeks");

        Assert.Equal(1, run.Code);
        Assert.Equal("Fejl: Databasen er låst.", run.Error.Trim());
    }

    [Fact]
    public async Task A_stopped_command_says_so()
    {
        using var stop = new CancellationTokenSource();
        await stop.CancelAsync();

        var run = await new CliRun.Setup(_services) { Stop = stop.Token }.Run("indeks");

        Assert.Equal(1, run.Code);
        Assert.Contains("Afbrudt", run.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_real_program_writes_utf8_without_a_mark_to_a_pipe()
    {
        var program = Path.Combine(AppContext.BaseDirectory, "stifinder-cli.exe");
        Assert.True(File.Exists(program), program);
        var start = new ProcessStartInfo(program, ["hjælp"]) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        start.Environment["STIFINDER_DATA"] = _temp.Combine("program");

        using var process = Process.Start(start)!;
        using var bytes = new MemoryStream();
        await process.StandardOutput.BaseStream.CopyToAsync(bytes, TestContext.Current.CancellationToken);
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);

        Assert.Equal(0, process.ExitCode);
        Assert.Equal((byte)'s', bytes.ToArray()[0]);
        Assert.Contains("søgning", Encoding.UTF8.GetString(bytes.ToArray()), StringComparison.Ordinal);
    }
}
