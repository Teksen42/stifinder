using Stifinder.Core.Model;
using Stifinder.Core.Windows;

namespace Stifinder.Core.Tests.Windows;

public sealed class InstallerCommandsTests
{
    private const string Exe = @"C:\Programmer\Stifinder.exe";
    private readonly FakeWindows _windows = new();

    [Fact]
    public void Installing_adds_the_menu_and_leaves_autostart_to_the_user()
    {
        Assert.Equal(0, InstallerCommands.Run(InstallerCommand.InstallMenu, _windows, _windows, Exe));

        Assert.Equal(["menu " + Exe], _windows.Log);
    }

    [Fact]
    public void Removing_takes_the_menu_and_autostart()
    {
        Assert.Equal(0, InstallerCommands.Run(InstallerCommand.RemoveMenu, _windows, _windows, Exe));

        Assert.Equal(["menu væk", "autostart False"], _windows.Log);
    }

    /// <summary>There is no window to show an error in, so the installer reads the exit code.</summary>
    [Fact]
    public void A_failure_becomes_an_exit_code()
    {
        _windows.Failure = new UnauthorizedAccessException();

        Assert.Equal(1, InstallerCommands.Run(InstallerCommand.InstallMenu, _windows, _windows, Exe));
    }

    private sealed class FakeWindows : IShellMenu, IAutostart
    {
        public List<string> Log { get; } = [];

        public Exception? Failure { get; set; }

        public bool IsInstalled => false;

        public bool ClassicMenuEnabled { get; set; }

        public bool IsEnabled => false;

        public void Install(string applicationPath) => Do("menu " + applicationPath);

        public void Remove() => Do("menu væk");

        public void SetEnabled(bool enabled, string applicationPath) => Do("autostart " + enabled);

        private void Do(string what)
        {
            if (Failure is not null)
            {
                throw Failure;
            }

            Log.Add(what);
        }
    }
}
