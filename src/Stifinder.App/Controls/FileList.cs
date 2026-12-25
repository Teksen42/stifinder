using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Stifinder.App.Controls;

/// <summary>A list where several chosen rows can be dragged together: pressing on one of them does not let go of the others.</summary>
internal sealed class FileList : ListBox
{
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
