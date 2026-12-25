using System.Windows;
using System.Windows.Media;
using Stifinder.App.Theme;

namespace Stifinder.App.Tests;

/// <summary>
/// WCAG AA: text at least 4.5 to 1, and what is needed to see a field or a scroll bar at least 3 to 1. Everything in the
/// window is glass, so a colour is measured on all the layers it can lie on, and at both ends of a gradient.
/// </summary>
public sealed class ContrastTests
{
    // Where the text of the lists, the pages, the menus and the search field is drawn, from the back to the front.
    private static readonly string[][] Grounds =
    [
        ["Paper"],
        ["Paper", "PanelFill"],
        ["Paper", "CardFill"],
        ["Paper", "PanelFill", "CardFill"],
        ["Paper", "FieldFill"],
        ["Paper", "PanelFill", "Hover"],
        ["Paper", "PanelFill", "Selected"],
        ["Paper", "PanelFill", "AccentSoft"],
        ["Paper", "PopFill"],
        ["Paper", "PopFill", "Selected"],
    ];

    private static readonly string[][] Pages = [["Paper"], ["Paper", "PanelFill"], ["Paper", "PanelFill", "CardFill"]];

    [Theory]
    [InlineData("Dark")]
    [InlineData("Light")]
    public void Text_can_be_read_everywhere(string theme) => UiThread.Run(() =>
    {
        var palette = Load(theme);
        foreach (var ink in (string[])["Ink", "Ink2", "Ink3", "Accent", "Danger"])
        {
            Assert.All(Grounds, ground => AtLeast(4.5, palette, ink, ground));
        }

        AtLeast(4.5, palette, "AccentInk", ["Accent"]);
        AtLeast(4.5, palette, "AccentInk", ["AccentHover"]);
        AtLeast(4.5, palette, "Stifinder.Preview.Keyword", ["Paper", "PanelFill", "CardFill"]);
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData("Dark")]
    [InlineData("Light")]
    public void Fields_scroll_bars_and_focus_can_be_seen(string theme) => UiThread.Run(() =>
    {
        var palette = Load(theme);
        Assert.All(Pages, page => AtLeast(3, palette, "Thumb", page));
        Assert.All(Pages, page => AtLeast(3, palette, "ThumbHover", page));
        Assert.All(Pages, page => AtLeast(3, palette, "Accent", page)); // the ring around what has the keyboard
        Assert.All(Pages, page => Assert.All(Layers(palette, page), ground => Assert.InRange(Ratio(Over(Colours(palette["InputEdge"])[^1], ground), ground), 3, 21)));
        return Task.CompletedTask;
    });

    [Fact]
    public void The_three_themes_have_the_same_names() => UiThread.Run(() =>
    {
        var dark = Names("Dark");
        Assert.NotEmpty(dark);
        Assert.Equal(dark, Names("Light"));
        Assert.Equal(dark, Names("Contrast"));
        return Task.CompletedTask;

        static string[] Names(string theme) => [.. Load(theme).Keys.Cast<string>().Order(StringComparer.Ordinal)];
    });

    [Theory]
    [InlineData(1, 1240, 820, 1)]
    [InlineData(1.5, 1240, 820, 1.5)]
    [InlineData(2.25, 1240, 820, 1.7)] // Bigger would leave less than the smallest window shows.
    [InlineData(2.25, 1920, 1080, 2.25)]
    [InlineData(1.5, 720, 480, 1)]
    public void Bigger_text_never_squeezes_the_window(double wanted, double width, double height, double expected) =>
        Assert.Equal(expected, TextSize.Fit(wanted, new Size(width, height), new Size(720, 480)), 3);

    private static ResourceDictionary Load(string theme) =>
        (ResourceDictionary)Application.LoadComponent(new Uri($"/Stifinder;component/Theme/{theme}.xaml", UriKind.Relative));

    private static void AtLeast(double least, ResourceDictionary palette, string name, string[] ground) =>
        Assert.All(Layers(palette, ground), under => Assert.All(Colours(palette[name]), colour =>
        {
            var ratio = Ratio(Over(colour, under), under);
            Assert.True(ratio >= least, $"{name} on {string.Join(" + ", ground)} is {ratio:0.00} to 1");
        }));

    /// <summary>Every colour a pile of layers can end up as.</summary>
    private static List<Color> Layers(ResourceDictionary palette, string[] names) =>
        names.Skip(1).Aggregate(Colours(palette[names[0]]), (under, name) => [.. under.SelectMany(ground => Colours(palette[name]).Select(colour => Over(colour, ground)))]);

    private static List<Color> Colours(object brush) => brush switch
    {
        SolidColorBrush solid => [solid.Color],
        GradientBrush gradient => [.. gradient.GradientStops.OrderBy(stop => stop.Offset).Select(stop => stop.Color)],
        _ => throw new ArgumentException($"{brush} has no colour.", nameof(brush)),
    };

    private static Color Over(Color colour, Color ground)
    {
        return Color.FromRgb(Mix(colour.R, ground.R), Mix(colour.G, ground.G), Mix(colour.B, ground.B));

        byte Mix(byte over, byte under) => (byte)Math.Round(((over * colour.A) + (under * (255 - colour.A))) / 255.0);
    }

    private static double Ratio(Color a, Color b)
    {
        var (x, y) = (Luminance(a), Luminance(b));
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    private static double Luminance(Color colour)
    {
        return (0.2126 * Part(colour.R)) + (0.7152 * Part(colour.G)) + (0.0722 * Part(colour.B));

        static double Part(byte value)
        {
            var share = value / 255.0;
            return share <= 0.04045 ? share / 12.92 : Math.Pow((share + 0.055) / 1.055, 2.4);
        }
    }
}
