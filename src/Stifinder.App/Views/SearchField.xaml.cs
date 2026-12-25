using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Stifinder.App.Theme;
using Stifinder.App.ViewModels;

namespace Stifinder.App.Views;

/// <summary>
/// The one search field. On the front page it is large and in the middle; everywhere else it sits in the title bar.
/// It is the same control all the way, so the text and the cursor stay when it moves.
/// </summary>
internal sealed partial class SearchField : UserControl
{
    public SearchField()
    {
        InitializeComponent();
        Box.PreviewKeyDown += OnKeyDown;
        Box.TextChanged += OnTextChanged;
    }

    private SearchViewModel? Search => DataContext as SearchViewModel;

    public void FocusText(bool selectAll)
    {
        Box.Focus();
        Keyboard.Focus(Box);
        if (selectAll)
        {
            Box.SelectAll();
        }
        else
        {
            Box.CaretIndex = Box.Text.Length;
        }
    }

    /// <param name="hero">1 on the front page and 0 in the title bar.</param>
    public void SetSize(double hero, double width, double height)
    {
        Width = width;
        Height = height;
        Glass.Corner = 10 + (hero * 12);
        Box.FontSize = 14 + (hero * 5);
        Lens.FontSize = 14 + (hero * 5);
        Inside.Margin = new Thickness(13 + (hero * 9), 0, 4 + (hero * 10), 0);
    }

    /// <summary>A text put in by the program, such as an example, leaves the cursor at the start. It belongs at the end.</summary>
    private void OnTextChanged(object sender, TextChangedEventArgs e)
    {
        if (Box.CaretIndex == 0 && Box.SelectionLength == 0 && e.Changes.Any(change => change.AddedLength > 1 && change.AddedLength == Box.Text.Length))
        {
            Box.CaretIndex = Box.Text.Length;
        }
    }

    private async void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (Search is not { } search)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Down:
                search.MoveDown();
                e.Handled = search.Selected is not null;
                SayChosen(search);
                break;
            case Key.Up:
                search.MoveUp();
                e.Handled = true;
                SayChosen(search);
                break;
            case Key.Space when search.IsPicked && Keyboard.Modifiers == ModifierKeys.None:
                e.Handled = true;
                (Window.GetWindow(this)?.DataContext as MainViewModel)?.Preview.ToggleQuick();
                break;
            case Key.Enter when Keyboard.Modifiers == ModifierKeys.Control:
                e.Handled = true;
                if (search.ShowInFolderCommand.CanExecute(null))
                {
                    search.ShowInFolderCommand.Execute(null);
                }

                break;
            case Key.Enter:
                e.Handled = true;
                await search.EnterAsync();
                break;
        }
    }

    /// <summary>The keyboard never leaves the field, so a screen reader would not notice that another hit is chosen.</summary>
    private void SayChosen(SearchViewModel search) => Spoken.Say(Box, search.Selected?.SpokenName ?? "Søgefeltet");

    private void OnClear(object sender, RoutedEventArgs e)
    {
        if (Search is { } search)
        {
            search.Question = "";
            FocusText(selectAll: false);
        }
    }
}
