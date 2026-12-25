using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Stifinder.App.Text;
using Stifinder.App.ViewModels;

namespace Stifinder.App.Views;

internal sealed partial class PathBar : UserControl
{
    public PathBar()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.NewValue is MainViewModel main)
            {
                main.PropertyChanged += OnMainChanged;
            }
        };
    }

    /// <summary>The nearest paths, when the one that was typed is wrong.</summary>
    public ContextMenu? GuessMenu { get; private set; }

    private MainViewModel Main => (MainViewModel)DataContext;

    private void OnMainChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.PathGuesses))
        {
            GuessMenu = MenuPresenter.Show(
                PathBox,
                [.. Main.PathGuesses.Select(guess => new MenuEntry(
                    Main.FriendlyPath(guess.Entry.Path), guess.Entry.IsFolder ? Glyphs.Folder : Glyphs.OpenFile, () => Main.TakePathGuessCommand.Execute(guess)))],
                Main.Actions,
                atMouse: false);
        }
    }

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
