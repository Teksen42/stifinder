using Microsoft.Win32;

namespace Stifinder.Core.Tests.Windows;

/// <summary>A throwaway key that stands in for HKEY_CURRENT_USER, so the tests never reach the real settings.</summary>
public sealed class TestRegistry : IDisposable
{
    private const string Parent = @"Software\StifinderTest";
    private readonly string _name = Guid.NewGuid().ToString("N");

    public TestRegistry() => Root = Registry.CurrentUser.CreateSubKey($@"{Parent}\{_name}");

    public RegistryKey Root { get; }

    public object? Value(string key, string? name = null)
    {
        using var opened = Root.OpenSubKey(key);
        return opened?.GetValue(name);
    }

    public bool Exists(string key)
    {
        using var opened = Root.OpenSubKey(key);
        return opened is not null;
    }

    public string[] SubKeys(string key)
    {
        using var opened = Root.OpenSubKey(key);
        return opened?.GetSubKeyNames() ?? [];
    }

    public void Set(string key, string? name, object value)
    {
        using var opened = Root.CreateSubKey(key);
        opened.SetValue(name, value);
    }

    public void Dispose()
    {
        Root.Dispose();
        Registry.CurrentUser.DeleteSubKeyTree($@"{Parent}\{_name}", throwOnMissingSubKey: false);
        try
        {
            // Fails while another test still has its key there, and the last one out removes it.
            Registry.CurrentUser.DeleteSubKey(Parent, throwOnMissingSubKey: false);
        }
        catch (InvalidOperationException)
        {
        }
    }
}
