using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Stifinder.App.Controls;
using Stifinder.App.ViewModels;

namespace Stifinder.App.Views;

/// <summary>Turns menu entries into a menu on screen.</summary>
internal static class MenuPresenter
{
    public static ContextMenu? Show(UIElement target, IReadOnlyList<MenuEntry> entries, ItemActions actions, bool atMouse = true)
    {
        if (entries.Count == 0)
        {
            return null;
        }

        var menu = Build(entries, actions);
        menu.PlacementTarget = target;
        menu.Placement = atMouse ? PlacementMode.MousePoint : PlacementMode.Bottom;
        menu.IsOpen = true;
        return menu;
    }

    public static ContextMenu Build(IReadOnlyList<MenuEntry> entries, ItemActions actions)
    {
        // The menu has room around it for its shadow, so it is moved back under the cursor.
        var menu = new ContextMenu { HorizontalOffset = -14, VerticalOffset = -6 };
        foreach (var entry in entries)
        {
            if (entry.IsSeparator)
            {
                menu.Items.Add(new Separator());
                continue;
            }

            var item = new MenuItem
            {
                Header = entry.Text,
                InputGestureText = entry.Shortcut ?? "",
                IsEnabled = entry.IsEnabled,
                IsChecked = entry.IsChecked == true,
                Icon = MakeIcon(entry, actions),
            };
            AutomationProperties.SetName(item, entry.Text);
            item.Click += (_, _) => entry.Run?.Invoke();
            menu.Items.Add(item);
        }

        return menu;
    }

    private static UIElement MakeIcon(MenuEntry entry, ItemActions actions)
    {
        if (entry.EditorId is { } id && actions.Editors.FirstOrDefault(editor => editor.Id == id) is { } editor)
        {
            return new FileIcon { Path = editor.ExecutablePath, IsProgram = true, Width = 16, Height = 16 };
        }

        var glyph = new TextBlock { Text = entry.Glyph, FontSize = 15 };
        glyph.SetResourceReference(FrameworkElement.StyleProperty, "Glyph");
        TextOptions.SetTextFormattingMode(glyph, TextFormattingMode.Ideal);
        return glyph;
    }
}
