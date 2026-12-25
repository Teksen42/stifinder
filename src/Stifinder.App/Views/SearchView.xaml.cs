using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Stifinder.App.ViewModels;

namespace Stifinder.App.Views;

/// <summary>The hits. The keyboard focus stays in the search field; a click chooses, and a double click opens.</summary>
internal sealed partial class SearchView : UserControl
{
    private SearchViewModel? _search;

    public SearchView()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (_search is not null)
            {
                _search.PropertyChanged -= OnSearchChanged;
            }

            _search = e.NewValue as SearchViewModel;
            if (_search is not null)
            {
                _search.PropertyChanged += OnSearchChanged;
            }
        };
    }

    private void OnSearchChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SearchViewModel.Selected) && _search?.Selected is { } hit && !ReferenceEquals(hit, _search.Best))
        {
            List.ScrollIntoView(hit);
        }
    }

    private void OnPress(object sender, MouseButtonEventArgs e)
    {
        if (HitAt(e.OriginalSource) is { } hit && _search is not null)
        {
            _search.Selected = hit;
        }
    }

    private void OnDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left && HitAt(e.OriginalSource) is { } hit)
        {
            _search?.OpenCommand.Execute(hit);
        }
    }

    private void OnBestPress(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2 && _search?.Best is { } best)
        {
            _search.OpenCommand.Execute(best);
        }
    }

    private void OnMenu(object sender, ContextMenuEventArgs e) => ShowMenu(e, HitAt(e.OriginalSource));

    private void OnBestMenu(object sender, ContextMenuEventArgs e) => ShowMenu(e, _search?.Best);

    private void ShowMenu(ContextMenuEventArgs e, SearchHitViewModel? hit)
    {
        e.Handled = true;
        if (hit is not null && _search is not null && Window.GetWindow(this)?.DataContext is MainViewModel main)
        {
            _search.Selected = hit;
            MenuPresenter.Show(List, ItemMenu.ForItems([new MenuTarget(hit.Path, hit.IsFolder)], main.Actions), main.Actions);
        }
    }

    private static SearchHitViewModel? HitAt(object source) => (source as FrameworkElement)?.DataContext as SearchHitViewModel
        ?? ((source as FrameworkContentElement)?.DataContext as SearchHitViewModel);
}
