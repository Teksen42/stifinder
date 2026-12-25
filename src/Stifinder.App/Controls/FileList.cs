using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Stifinder.App.Controls;

/// <summary>A list where several chosen rows can be dragged together: pressing on one of them does not let go of the others.</summary>
internal sealed class FileList : ListBox
{
    [DllImport("user32.dll")]
    private static extern uint GetDoubleClickTime();

    private long _typedAt = long.MinValue;

    /// <summary>Raised by space on a row, except while the start of a name is being typed, where it belongs to the name.</summary>
    public event EventHandler? QuickLookRequested;

    protected override void OnTextInput(TextCompositionEventArgs e)
    {
        if (e.OriginalSource is not TextBox && !string.IsNullOrWhiteSpace(e.Text))
        {
            _typedAt = Environment.TickCount64;
        }

        base.OnTextInput(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        // ListBox forgets the typed letters after twice the time of a double click.
        var isTypingName = _typedAt != long.MinValue && Environment.TickCount64 - _typedAt < GetDoubleClickTime() * 2;
        if (e is { Key: Key.Space, OriginalSource: FileRow or FileList } && Keyboard.Modifiers == ModifierKeys.None && !isTypingName)
        {
            QuickLookRequested?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
            return;
        }

        base.OnKeyDown(e);
    }

    protected override DependencyObject GetContainerForItemOverride() => new FileRow();

    protected override bool IsItemItsOwnContainerOverride(object item) => item is FileRow;
}

internal sealed class FileRow : ListBoxItem
{
    private bool _choosesOnRelease;

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        _choosesOnRelease = IsSelected
            && Keyboard.Modifiers == ModifierKeys.None
            && ItemsControl.ItemsControlFromItemContainer(this) is ListBox { SelectedItems.Count: > 1 }
            && e.ClickCount == 1;
        if (_choosesOnRelease)
        {
            Focus();
            e.Handled = true;
            return;
        }

        base.OnMouseLeftButtonDown(e);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (_choosesOnRelease && ItemsControl.ItemsControlFromItemContainer(this) is ListBox list)
        {
            _choosesOnRelease = false;
            list.UnselectAll();
            IsSelected = true;
        }

        base.OnMouseLeftButtonUp(e);
    }
}
