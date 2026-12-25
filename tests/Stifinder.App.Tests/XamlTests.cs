using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Stifinder.App.Tests;

/// <summary>Reads the XAML files as text and looks for what a screen reader needs and for texts that do not belong in the window.</summary>
public sealed partial class XamlTests
{
    private static readonly string[] Shown = ["Text", "Content", "ToolTip", "Header", "Title", "AutomationProperties.Name", "AutomationProperties.HelpText"];

    [Fact]
    public void Whatever_changes_by_itself_is_also_said()
    {
        // LiveSetting is only a promise. Spoken.On is what keeps it.
        var live = Elements().Where(it => Value(it.Element, "AutomationProperties.LiveSetting") is "Polite" or "Assertive").ToList();

        Assert.NotEmpty(live);
        Assert.All(live, it => Assert.True(it.Element.Name.LocalName == "TextBlock" && Value(it.Element, "Spoken.On") is not null, Where(it)));
    }

    [Fact]
    public void A_button_without_words_has_a_name() => Assert.All(
        Elements().Where(it => it.Element.Name.LocalName is "Button" or "ToggleButton" or "RepeatButton" && !IsInTemplate(it.Element)),
        it =>
        {
            var words = (string?)it.Element.Attribute("Content");
            var hasWords = words is not null && (words.StartsWith('{') || words.Any(char.IsAsciiLetter));
            Assert.True(hasWords || Value(it.Element, "AutomationProperties.Name") is not null || HasNameFromStyle(it.Element), Where(it));
        });

    [Fact]
    public void Texts_are_calm_and_say_the_same_word_for_the_same_thing() => Assert.All(
        Elements().SelectMany(it => it.Element.Attributes().Where(a => Shown.Contains(a.Name.LocalName) && !a.Value.StartsWith("{Binding", StringComparison.Ordinal)).Select(a => (it.File, a.Value))),
        text =>
        {
            Assert.DoesNotContain("!", text.Value, StringComparison.Ordinal);
            Assert.DoesNotMatch(NotOurWords(), text.Value);
        });

    [GeneratedRegex(@"\b(indeks\w*|højreklik(s|ke)menu\w*|skraldespand\w*|downloads|settings|preview|API-nøgle|editor(en)?|cancel|copy|paste)\b", RegexOptions.IgnoreCase)]
    private static partial Regex NotOurWords();

    private static string Where((string File, XElement Element) it) => $"{it.File}: {it.Element.ToString()[..Math.Min(200, it.Element.ToString().Length)]}";

    private static string? Value(XElement element, string name) => element.Attributes().FirstOrDefault(a => a.Name.LocalName == name)?.Value;

    /// <summary>The parts of a scroll bar or a combo box belong to a control that has the name itself.</summary>
    private static bool IsInTemplate(XElement element) => element.Ancestors().Any(a => a.Name.LocalName == "ControlTemplate");

    private static bool HasNameFromStyle(XElement element) => element.Attribute("Style")?.Value is "{StaticResource PlaceRow}" or "{StaticResource ClearButton}"
        || element.Descendants().Any(child => child.Name.LocalName == "TextBlock" && Value(child, "Text") is not null);

    private static List<(string File, XElement Element)> Elements([CallerFilePath] string here = "")
    {
        var source = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "src"));
        var elements = Directory.GetFiles(source, "*.xaml", SearchOption.AllDirectories)
            .Where(path => !path.Contains(@"\obj\", StringComparison.Ordinal))
            .SelectMany(path => XDocument.Load(path).Descendants().Select(element => (Path.GetRelativePath(source, path), element)))
            .ToList();
        Assert.NotEmpty(elements);
        return elements;
    }
}
