using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Stifinder.App.Text;
using Stifinder.App.ViewModels;

namespace Stifinder.App.Views;

internal sealed partial class PathBar : UserControl
{
    public PathBar() => InitializeComponent();

    private MainViewModel Main => (MainViewModel)DataContext;

    private void OnStepsPress(object sender, MouseButtonEventArgs e)
    {
        if (ReferenceEquals(e.OriginalSource, Steps))
        {
            Main.EditPathCommand.Execute(null);
        }
    }

    private void OnMoreSteps(object sender, RoutedEventArgs e) => MenuPresenter.Show(
        (UIElement)sender,
        [.. Main.CrumbsAbove.Select(crumb => new MenuEntry(crumb.Name, Glyphs.Folder, () => Main.OpenCrumbCommand.Execute(crumb)))],
        Main.Actions,
        atMouse: false);

    private void OnPathBoxShown(object sender, DependencyPropertyChangedEventArgs e)
    {
        if ((bool)e.NewValue)
        {
            Dispatcher.InvokeAsync(() =>
            {
                PathBox.Focus();
                PathBox.SelectAll();
            });
        }
    }

    private void OnPathBoxLeft(object sender, KeyboardFocusChangedEventArgs e)
    {
        // Another program in front is not the same as leaving the field, and neither is the field's own menu.
        if (e.NewFocus is not (null or MenuBase or MenuItem))
        {
            Main.CancelPathCommand.Execute(null);
        }
    }
}
