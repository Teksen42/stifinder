using System.Windows;
using Microsoft.Win32;
using Stifinder.Preview;

namespace Stifinder.App.Theme;

internal enum ThemeKind
{
    Dark,
    Light,
    Contrast,
}

/// <summary>Follows Windows: dark or light, transparency, and high contrast.</summary>
internal static class ThemeManager
{
    private const string Personalize = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    // The preview is drawn with the names in Microsoft's Fluent theme and a few of its own. Here they get the colours of this window.
    private static readonly (string Theirs, string Ours)[] PreviewColours =
    [
        ("TextFillColorPrimaryBrush", "Ink"),
        ("TextFillColorSecondaryBrush", "Ink2"),
        ("TextFillColorTertiaryBrush", "Ink3"),
        ("AccentTextFillColorPrimaryBrush", "Accent"),
        ("AccentFillColorDefaultBrush", "Accent"),
        ("SubtleFillColorSecondaryBrush", "Selected"),
        ("SubtleFillColorTertiaryBrush", "Hover"),
        ("DividerStrokeColorDefaultBrush", "Line"),
        ("CardBackgroundFillColorDefaultBrush", "CardFill"),
        ("CardStrokeColorDefaultBrush", "CardEdge"),
        (PreviewResources.Glass, "PopFill"),
        (PreviewResources.GlassEdge, "PopEdge"),
    ];

    private static ResourceDictionary? _palette;
    private static ThemeKind? _forced;

    public static event EventHandler? Changed;

    public static ThemeKind Current { get; private set; }

    /// <summary>False when the user has turned transparency off. The window then gets a solid colour.</summary>
    public static bool IsTransparent { get; private set; }

    /// <param name="forced">Used by the pictures of the window; otherwise null.</param>
    public static void Start(ThemeKind? forced = null)
    {
        _forced = forced;
        Apply();
        SystemEvents.UserPreferenceChanged += (_, e) =>
        {
            if (e.Category is UserPreferenceCategory.General or UserPreferenceCategory.Color or UserPreferenceCategory.Accessibility)
            {
                Application.Current?.Dispatcher.InvokeAsync(Apply);
            }
        };
    }

    public static void Force(ThemeKind kind)
    {
        _forced = kind;
        Apply();
    }

    private static void Apply()
    {
        var kind = _forced ?? (SystemParameters.HighContrast ? ThemeKind.Contrast : Read("AppsUseLightTheme", 1) == 1 ? ThemeKind.Light : ThemeKind.Dark);
        var isTransparent = kind != ThemeKind.Contrast && Read("EnableTransparency", 1) == 1;
        if (_palette is not null && kind == Current && isTransparent == IsTransparent)
        {
            return;
        }

        Current = kind;
        IsTransparent = isTransparent;
        var next = new ResourceDictionary { Source = new Uri($"pack://application:,,,/Theme/{kind}.xaml") };
        foreach (var (theirs, ours) in PreviewColours)
        {
            next[theirs] = next[ours];
        }

        var merged = Application.Current.Resources.MergedDictionaries;
        merged.Add(next);
        if (_palette is not null)
        {
            merged.Remove(_palette);
        }

        _palette = next;
        Changed?.Invoke(null, EventArgs.Empty);
    }

    private static int Read(string name, int otherwise)
    {
        using var key = Registry.CurrentUser.OpenSubKey(Personalize);
        return key?.GetValue(name) as int? ?? otherwise;
    }
}
