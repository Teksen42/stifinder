using Stifinder.Core.Windows;

namespace Stifinder.Core.Tests.Windows;

public sealed class AutostartTests : IDisposable
{
    private const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private const string Exe = @"C:\Users\Åse Bæk\AppData\Local\Programs\Stifinder\Stifinder.exe";
    private readonly TestRegistry _registry = new();
    private readonly Autostart _autostart;

    public AutostartTests() => _autostart = new Autostart(_registry.Root);

    public void Dispose() => _registry.Dispose();

    [Fact]
    public void Is_off_to_begin_with()
    {
        Assert.False(_autostart.IsEnabled);
    }

    [Fact]
    public void Switched_on_starts_the_program_hidden()
    {
        _autostart.SetEnabled(true, Exe);

        Assert.True(_autostart.IsEnabled);
        Assert.Equal($"\"{Exe}\" --baggrund", _registry.Value(Run, "Stifinder"));
    }

    [Fact]
    public void Switched_off_removes_only_its_own_value()
    {
        _registry.Set(Run, "OneDrive", "noget");
        _autostart.SetEnabled(true, Exe);

        _autostart.SetEnabled(false, Exe);

        Assert.False(_autostart.IsEnabled);
        Assert.Null(_registry.Value(Run, "Stifinder"));
        Assert.Equal("noget", _registry.Value(Run, "OneDrive"));
    }

    [Fact]
    public void Switching_off_twice_is_harmless()
    {
        _autostart.SetEnabled(false, Exe);
        _autostart.SetEnabled(false, Exe);

        Assert.False(_autostart.IsEnabled);
    }

    /// <summary>Task Manager does not remove the entry. It writes 03 in a value of the same name.</summary>
    [Fact]
    public void Switched_off_in_task_manager_counts_as_off_and_can_be_switched_on_again()
    {
        _autostart.SetEnabled(true, Exe);
        _registry.Set(Approved, "Stifinder", new byte[] { 3, 0, 0, 0, 1, 2, 3, 4, 5, 6, 7, 8 });
        Assert.False(_autostart.IsEnabled);

        _autostart.SetEnabled(true, Exe);

        Assert.True(_autostart.IsEnabled);
    }

    [Fact]
    public void Approved_in_task_manager_counts_as_on()
    {
        _autostart.SetEnabled(true, Exe);
        _registry.Set(Approved, "Stifinder", new byte[] { 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 });

        Assert.True(_autostart.IsEnabled);
    }
}
