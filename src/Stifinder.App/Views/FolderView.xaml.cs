using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Stifinder.App.Controls;
using Stifinder.App.Platform;
using Stifinder.App.ViewModels;

namespace Stifinder.App.Views;

internal sealed partial class FolderView : UserControl
{
    private Point? _pressedAt;
    private FolderItemViewModel? _dropRow;
    private FolderViewModel? _folder;

    public FolderView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        List.SizeChanged += (_, e) => Columns.Fit(e.NewSize.Width);
        List.QuickLookRequested += (_, _) => OnQuickLook();
    }

    private ListColumns Columns => (ListColumns)Resources["Columns"];

#if DEBUG
    internal void Mark(params int[] rows)
    {
        List.SelectedItems.Clear();
        foreach (var row in rows)
        {
            List.SelectedItems.Add(List.Items[row]);
        }
    }

    /// <summary>Makes a row look as if the cursor is on it.</summary>
    internal void HoverForPicture(int row)
    {
        var container = (FileRow)List.ItemContainerGenerator.ContainerFromIndex(row);
        ((UIElement)container.Template.FindName("Editors", container)).Visibility = Visibility.Visible;
        ((Border)container.Template.FindName("Root", container)).SetResourceReference(Border.BackgroundProperty, "Hover");
    }

    /// <summary>The menu for the chosen rows, without opening it: an open menu is always moved to where the user can see it.</summary>
    internal ContextMenu MakeMenuForPicture() => MenuPresenter.Build(
        ItemMenu.ForItems([.. _folder!.Selection.Select(item => new MenuTarget(item.Path, item.IsFolder))], _folder.Actions, _folder), _folder.Actions);
#endif

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (_folder is not null)
        {
            _folder.SelectionRequested -= OnSelectionRequested;
        }

        _folder = e.NewValue as FolderViewModel;
        if (_folder is not null)
        {
            _folder.SelectionRequested += OnSelectionRequested;
        }
    }

    private void OnSelectionRequested(object? sender, SelectionRequest request) =>
        Dispatcher.InvokeAsync(
            () =>
            {
                List.SelectedItems.Clear();
                foreach (var item in request.Items)
                {
                    List.SelectedItems.Add(item);
                }

                var row = request.Items is [var first, ..] ? first : request.At;
                if (row is not null)
                {
                    List.ScrollIntoView(row);
                }

                if (request.Focus && row?.IsRenaming != true && IsVisible && !IsPathBeingWritten)
                {
                    List.UpdateLayout();
                    FocusRow(row);
                }
            },
            DispatcherPriority.Loaded);

    private MainViewModel? Main => Window.GetWindow(this)?.DataContext as MainViewModel;

    private bool IsPathBeingWritten => Main?.IsEditingPath == true;

    private void FocusRow(FolderItemViewModel? row)
    {
        if (row is not null && List.ItemContainerGenerator.ContainerFromItem(row) is UIElement container)
        {
            container.Focus();
        }
        else
        {
            List.Focus();
        }
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e) => _folder?.SetSelection([.. List.SelectedItems.Cast<FolderItemViewModel>()]);

    private void OnQuickLook()
    {
        // After a file is recycled the keyboard stands on a row that is not marked yet.
        if (List.SelectedItems.Count == 0 && Keyboard.FocusedElement is FileRow { DataContext: FolderItemViewModel row })
        {
            List.SelectedItems.Add(row);
        }

        Main?.Preview.ToggleQuick();
    }

    private void OnDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left && RowAt(e.OriginalSource) is { IsRenaming: false })
        {
            _folder?.OpenSelectedCommand.Execute(null);
        }
    }

    /// <summary>A click beside the rows lets go of the selection.</summary>
    private void OnEmptyPress(object sender, MouseButtonEventArgs e)
    {
        if (RowAt(e.OriginalSource) is null)
        {
            List.UnselectAll();
            List.Focus();
        }
    }

    // Right-click menu

    private void OnContextMenu(object sender, ContextMenuEventArgs e)
    {
        if (RowAt(e.OriginalSource) is { IsRenaming: true })
        {
            return; // the field with the name has a menu of its own
        }

        e.Handled = true;
        if (_folder is not { Folder: not null, Error: null } folder)
        {
            return;
        }

        // From the keyboard the menu belongs to the chosen rows; from the mouse to what is under the cursor.
        var fromKeyboard = e.CursorLeft < 0;
        if (!fromKeyboard && RowAt(e.OriginalSource) is null)
        {
            List.UnselectAll();
        }

        var targets = folder.Selection.Select(item => new MenuTarget(item.Path, item.IsFolder)).ToList();
        var place = fromKeyboard && List.SelectedItem is { } chosen && List.ItemContainerGenerator.ContainerFromItem(chosen) is UIElement row ? row : List;
        MenuPresenter.Show(place, ItemMenu.ForItems(targets, folder.Actions, folder), folder.Actions, atMouse: !fromKeyboard);
    }

    // Rename in place

    private void OnRenameLoaded(object sender, RoutedEventArgs e)
    {
        var box = (TextBox)sender;
        box.Focus();
        var row = (FolderItemViewModel)box.DataContext;

        // The type stays when a new name is typed.
        var stem = row.IsFolder ? row.Name.Length : Path.GetFileNameWithoutExtension(row.Name).Length;
        box.Select(0, stem == 0 ? row.Name.Length : stem);
    }

    private async void OnRenameKey(object sender, KeyEventArgs e)
    {
        var row = (FolderItemViewModel)((TextBox)sender).DataContext;
        switch (e.Key)
        {
            case Key.Enter:
                e.Handled = true;
                await _folder!.CommitRenameAsync(row);
                FocusRow(row);
                break;
            case Key.Escape:
                e.Handled = true;
                FolderViewModel.CancelRename(row);
                FocusRow(row);
                break;
        }
    }

    private async void OnRenameLeft(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (e.NewFocus is not (MenuBase or MenuItem) && ((TextBox)sender).DataContext is FolderItemViewModel row && _folder is not null)
        {
            await _folder.CommitRenameAsync(row);
        }
    }

    // Dragging out

    private void OnPress(object sender, MouseButtonEventArgs e) =>
        _pressedAt = RowAt(e.OriginalSource) is { IsRenaming: false } && !IsInButton(e.OriginalSource) ? e.GetPosition(List) : null;

    private void OnDragStart(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _pressedAt is not { } from || _folder is not { Selection.Count: > 0 } folder)
        {
            return;
        }

        var way = e.GetPosition(List) - from;
        if (Math.Abs(way.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(way.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        _pressedAt = null;
        folder.Actions.Host.LetGoOfFiles(); // whoever they are dropped on may move them
        var data = new DataObject(DataFormats.FileDrop, folder.Selection.Select(item => item.Path).ToArray());
        var effect = DragDrop.DoDragDrop(List, data, DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link);
        if (effect != DragDropEffects.None)
        {
            _ = folder.RefreshAsync();
        }
    }

    // Dropping in

    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.Handled = true;
        var (paths, target) = (FileData.Paths(e.Data), TargetOf(e));
        SetDropRow(paths.Count > 0 && RowAt(e.OriginalSource) is { IsFolder: true } row && !paths.Contains(row.Path, StringComparer.OrdinalIgnoreCase) ? row : null);
        e.Effects = paths.Count == 0 || target is null || !IsUseful(paths, target, e) ? DragDropEffects.None : ShouldMove(paths, target, e) ? DragDropEffects.Move : DragDropEffects.Copy;
    }

    private void OnDragLeave(object sender, DragEventArgs e) => SetDropRow(null);

    private async void OnDrop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        var (paths, target) = (FileData.Paths(e.Data), TargetOf(e));
        SetDropRow(null);
        if (paths.Count > 0 && target is not null && _folder is not null && IsUseful(paths, target, e))
        {
            var move = ShouldMove(paths, target, e);
            e.Effects = DragDropEffects.Copy; // The move is done here, so the sender must not delete anything afterwards.
            await _folder.DropAsync(paths, target, move);
        }
    }

    private string? TargetOf(DragEventArgs e) => RowAt(e.OriginalSource) is { IsFolder: true } row ? row.Path : _folder?.Folder;

    /// <summary>The same rule as Windows: move on the same drive, copy to another one, and Ctrl or Shift decides.</summary>
    private static bool ShouldMove(IReadOnlyList<string> paths, string target, DragEventArgs e)
    {
        if (e.KeyStates.HasFlag(DragDropKeyStates.ControlKey) || !e.AllowedEffects.HasFlag(DragDropEffects.Move))
        {
            return false;
        }

        return e.KeyStates.HasFlag(DragDropKeyStates.ShiftKey)
            || paths.All(path => string.Equals(Path.GetPathRoot(path), Path.GetPathRoot(target), StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsUseful(IReadOnlyList<string> paths, string target, DragEventArgs e) =>
        !ShouldMove(paths, target, e) || paths.Any(path => !string.Equals(Path.GetDirectoryName(path), target, StringComparison.OrdinalIgnoreCase) && !string.Equals(path, target, StringComparison.OrdinalIgnoreCase));

    private void SetDropRow(FolderItemViewModel? row)
    {
        if (ReferenceEquals(_dropRow, row))
        {
            return;
        }

        if (_dropRow is not null)
        {
            _dropRow.IsDropTarget = false;
        }

        _dropRow = row;
        if (row is not null)
        {
            row.IsDropTarget = true;
        }
    }

    private static FolderItemViewModel? RowAt(object source) => Above<FileRow>(source)?.DataContext as FolderItemViewModel;

    private static bool IsInButton(object source) => Above<Button>(source) is not null;

    private static T? Above<T>(object source)
        where T : DependencyObject
    {
        for (var at = source as DependencyObject; at is not null; at = at is Visual ? VisualTreeHelper.GetParent(at) : LogicalTreeHelper.GetParent(at))
        {
            if (at is T found)
            {
                return found;
            }
        }

        return null;
    }
}
