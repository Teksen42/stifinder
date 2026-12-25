namespace Stifinder.App.ViewModels;

/// <summary>One line in a right-click menu. <see cref="EditorId"/> shows the editor's own icon instead of the glyph.</summary>
internal sealed record MenuEntry(string Text, string? Glyph, Action? Run, string? Shortcut = null, string? EditorId = null)
{
    public static MenuEntry Separator { get; } = new("", null, null);

    public bool IsSeparator => ReferenceEquals(this, Separator);

    public bool IsEnabled { get; init; } = true;

    public bool? IsChecked { get; init; }
}
