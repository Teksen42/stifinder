using static Stifinder.Core.Text.Speech;

namespace Stifinder.App.Shell;

/// <summary>A key combination that works in the whole of Windows, written like "Win+Shift+F".</summary>
internal sealed record HotkeyGesture(uint Modifiers, uint Key)
{
    private const uint Alt = 1;
    private const uint Control = 2;
    private const uint Shift = 4;
    private const uint Windows = 8;

    /// <summary>Combinations that neither Windows nor the common programs use. The first is the default.</summary>
    public static IReadOnlyList<string> Choices { get; } = ["Win+Shift+F", "Ctrl+Alt+F", "Ctrl+Alt+Space", "Ctrl+Shift+Space", "Win+Alt+F"];

    public static HotkeyGesture? Parse(string text)
    {
        uint modifiers = 0;
        uint key = 0;
        foreach (var part in text.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            switch (part.ToUpperInvariant())
            {
                case "WIN":
                    modifiers |= Windows;
                    break;
                case "CTRL":
                    modifiers |= Control;
                    break;
                case "ALT":
                    modifiers |= Alt;
                    break;
                case "SHIFT":
                    modifiers |= Shift;
                    break;
                case "SPACE":
                    key = 0x20;
                    break;
                case [>= 'A' and <= 'Z' or >= '0' and <= '9'] letter:
                    key = letter[0];
                    break;
                default:
                    return null;
            }
        }

        // Shift alone would take a normal letter away from the keyboard.
        return key != 0 && (modifiers & ~Shift) != 0 ? new(modifiers, key) : null;
    }

    public static string DisplayName(string text) => text.Replace("Space", Say("Mellemrum", "Space"), StringComparison.Ordinal).Replace("+", " + ", StringComparison.Ordinal);
}
