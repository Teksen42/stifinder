using System.Windows;
using System.Windows.Media;

namespace Stifinder.Preview.Views;

/// <summary>Puts the light or dark defaults of <see cref="PreviewResources"/> on the pane.</summary>
internal static class Palette
{
    // Name, light and dark. A name of a theme brush is followed as it is, so the accent colour is the user's own.
    private static readonly (string Name, object Light, object Dark)[] Defaults =
    [
        (PreviewResources.Keyword, "AccentTextFillColorPrimaryBrush", "AccentTextFillColorPrimaryBrush"),
        (PreviewResources.Comment, "TextFillColorSecondaryBrush", "TextFillColorSecondaryBrush"),
        (PreviewResources.CodeString, Brush(0xFF, 0xA3, 0x45, 0x0C), Brush(0xFF, 0xF2, 0xB2, 0x7E)),
        (PreviewResources.CodeNumber, Brush(0xFF, 0xB0, 0x30, 0x6A), Brush(0xFF, 0xF2, 0x9B, 0xC0)),
        (PreviewResources.CodeName, Brush(0xFF, 0x1F, 0x5F, 0xBF), Brush(0xFF, 0x9C, 0xC2, 0xFF)),
        (PreviewResources.Checker, Brush(0x0E, 0x00, 0x00, 0x00), Brush(0x10, 0xFF, 0xFF, 0xFF)),
        (PreviewResources.Glass, Brush(0xD9, 0xFC, 0xFC, 0xFC), Brush(0xD0, 0x26, 0x26, 0x28)),
        (PreviewResources.GlassEdge, Brush(0x26, 0x00, 0x00, 0x00), Brush(0x2E, 0xFF, 0xFF, 0xFF)),
        (PreviewResources.Paper, Brush(0xFF, 0xFF, 0xFF, 0xFF), Brush(0xFF, 0xFF, 0xFF, 0xFF)),
    ];

    /// <param name="text">The colour of ordinary text, which tells whether the theme is dark.</param>
    public static void Apply(FrameworkElement pane, Brush? text)
    {
        var isDark = text is SolidColorBrush { Color: var colour } && colour.R + colour.G + colour.B > 384;
        var outside = pane.Parent as FrameworkElement;
        foreach (var (name, light, dark) in Defaults)
        {
            if ((outside?.TryFindResource(name) ?? Application.Current?.TryFindResource(name)) is Brush)
            {
                pane.Resources.Remove(name);
                continue;
            }

            var value = SystemParameters.HighContrast && name.StartsWith("Stifinder.Preview.", StringComparison.Ordinal) && light is SolidColorBrush { Color.A: 0xFF } && name != PreviewResources.Paper
                ? "TextFillColorPrimaryBrush"
                : isDark ? dark : light;
            var brush = value as Brush ?? pane.TryFindResource(value) as Brush ?? SystemColors.WindowTextBrush;
            if (!ReferenceEquals(pane.Resources[name], brush))
            {
                pane.Resources[name] = brush;
            }
        }
    }

    private static SolidColorBrush Brush(byte a, byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
        brush.Freeze();
        return brush;
    }
}
