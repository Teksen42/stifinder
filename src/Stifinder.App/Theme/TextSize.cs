using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace Stifinder.App.Theme;

/// <summary>
/// Windows' own setting for bigger text (Tilgængelighed, Tekststørrelse). WPF does not follow it, so everything in the
/// window is drawn bigger instead, and menus and tooltips with it.
/// </summary>
internal static class TextSize
{
    private const double Biggest = 2.25;
    private const string Scale = "TextScale";
    private static double? _forced;

    /// <summary>How much bigger things are drawn right now.</summary>
    public static double Current { get; private set; } = 1;

    /// <summary>Used by the pictures of the window.</summary>
    public static void Force(double factor) => _forced = factor;

    /// <summary>What Windows asks for: 1 for normal text and up to 2.25.</summary>
    public static double Wanted()
    {
        if (_forced is { } forced)
        {
            return forced;
        }

        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Accessibility");
        return Math.Clamp((key?.GetValue("TextScaleFactor") as int? ?? 100) / 100.0, 1, Biggest);
    }

    /// <summary>What a window has room for: never so big that less is left than the smallest window shows.</summary>
    public static double Fit(double wanted, Size window, Size smallest) =>
        Math.Clamp(Math.Floor(Math.Min(window.Width / smallest.Width, window.Height / smallest.Height) * 20) / 20, 1, wanted);

    public static void Use(double factor)
    {
        if (factor != Current)
        {
            Current = factor;
            var scale = new ScaleTransform(factor, factor);
            scale.Freeze();
            Application.Current.Resources[Scale] = scale;
        }
    }
}
