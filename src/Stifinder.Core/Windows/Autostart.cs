using Microsoft.Win32;
using Stifinder.Core.Model;

namespace Stifinder.Core.Windows;

/// <summary>Starts the program with Windows, hidden in the tray, through the user's own Run key.</summary>
/// <param name="currentUser">HKEY_CURRENT_USER. Tests hand in a throwaway key.</param>
public sealed class Autostart(RegistryKey currentUser) : IAutostart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    // Where Task Manager remembers what the user has switched off. The first byte is odd when it is off.
    private const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private const string ValueName = "Stifinder";

    public Autostart()
        : this(Registry.CurrentUser)
    {
    }

    public bool IsEnabled
    {
        get
        {
            using var run = currentUser.OpenSubKey(RunKey);
            using var approved = currentUser.OpenSubKey(ApprovedKey);
            var switchedOff = approved?.GetValue(ValueName) is byte[] { Length: > 0 } state && (state[0] & 1) == 1;
            return run?.GetValue(ValueName) is string && !switchedOff;
        }
    }

    public void SetEnabled(bool enabled, string applicationPath)
    {
        using (var approved = currentUser.OpenSubKey(ApprovedKey, writable: true))
        {
            approved?.DeleteValue(ValueName, throwOnMissingValue: false);
        }

        if (enabled)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(applicationPath);
            using var run = currentUser.CreateSubKey(RunKey);
            run.SetValue(ValueName, $"\"{applicationPath}\" {StartArgumentsParser.Background}");
        }
        else
        {
            using var run = currentUser.OpenSubKey(RunKey, writable: true);
            run?.DeleteValue(ValueName, throwOnMissingValue: false);
        }
    }
}
