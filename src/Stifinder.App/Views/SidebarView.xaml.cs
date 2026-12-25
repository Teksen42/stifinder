using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Stifinder.App.Platform;
using Stifinder.App.Text;
using Stifinder.App.Theme;
using Stifinder.App.ViewModels;
using static Stifinder.Core.Text.Speech;

namespace Stifinder.App.Views;

internal sealed partial class SidebarView : UserControl
{
    public SidebarView()
    {
        InitializeComponent();
        Places.LayoutUpdated += (_, _) => MovePill();
        DragEnter += OnDrag;
        DragOver += OnDrag;
        DragLeave += (_, _) => SetPinTarget(false);
        Drop += OnDrop;
    }

    private SidebarViewModel? Sidebar => DataContext as SidebarViewModel;

    /// <summary>Follows the active item. Runs after every layout, and does something only when the item is elsewhere.</summary>
    private void MovePill()
    {
        var active = Sidebar?.Items.FirstOrDefault(item => item.IsActive);
        if (active is null || Places.ItemContainerGenerator.ContainerFromItem(active) is not ContentPresenter { ActualHeight: > 0 } row)
        {
            Pill.Visibility = Visibility.Collapsed;
            return;
        }

        // The row may have air above it, and the button is always at the bottom.
        var y = Math.Round(row.TranslatePoint(new Point(0, row.ActualHeight - 35), Places).Y);
        if (Pill.Visibility != Visibility.Visible)
        {
            Pill.Visibility = Visibility.Visible;
            PillPlace.BeginAnimation(TranslateTransform.YProperty, null);
            PillPlace.Y = y;
            Pill.Tag = y;
        }
        else if (Pill.Tag is not double goal || goal != y)
        {
            Pill.Tag = y;
            Motion.To(PillPlace, TranslateTransform.YProperty, y, 200);
        }
    }

    private void OnContextMenu(object sender, ContextMenuEventArgs e)
    {
        e.Handled = true;
        if (((FrameworkElement)sender).DataContext is not SidebarItem { Location.Path: { } path } item || Window.GetWindow(this)?.DataContext is not MainViewModel main)
        {
            return;
        }

        var menu = ItemMenu.ForItems([new MenuTarget(path, true)], main.Actions).Where(entry => entry.Text != ItemMenu.ShowInFolder).ToList();
        if (item.IsPinned)
        {
            menu.Insert(1, new MenuEntry(Say("Frigør", "Unpin"), Glyphs.Unpin, () => Sidebar!.UnpinCommand.Execute(item)));
        }

        MenuPresenter.Show((UIElement)sender, menu, main.Actions);
    }

    private void OnDrag(object sender, DragEventArgs e)
    {
        var canPin = Sidebar?.CanPin(FileData.Paths(e.Data)) == true;
        e.Effects = canPin ? DragDropEffects.Link : DragDropEffects.None;
        e.Handled = true;
        SetPinTarget(canPin);
    }

    private async void OnDrop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        SetPinTarget(false);
        var paths = FileData.Paths(e.Data);
        if (Sidebar is { } sidebar && sidebar.CanPin(paths) && Window.GetWindow(this)?.DataContext is MainViewModel main)
        {
            await sidebar.PinAsync(paths, main.Current);
        }
    }

    private void SetPinTarget(bool isTarget)
    {
        if (Sidebar is { } sidebar)
        {
            sidebar.IsPinTarget = isTarget;
        }
    }
}
