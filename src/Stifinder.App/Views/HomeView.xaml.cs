using System.Windows;
using System.Windows.Controls;
using Stifinder.App.ViewModels;

namespace Stifinder.App.Views;

internal sealed partial class HomeView : UserControl
{
    public HomeView() => InitializeComponent();

    /// <summary>Raised when the place for the search field has moved on screen.</summary>
    public event EventHandler? SearchSpotMoved;

    /// <summary>Where the search field rests before anything is scrolled.</summary>
    public Rect? SpotIn(FrameworkElement root)
    {
        if (!SearchSpot.IsVisible || SearchSpot.ActualWidth == 0)
        {
            return null;
        }

        var place = SearchSpot.TranslatePoint(new Point(0, Scroller.VerticalOffset), root);
        return new Rect(place, SearchSpot.RenderSize);
    }

    public double Scrolled => Scroller.VerticalOffset;

    private HomeViewModel Home => (HomeViewModel)DataContext;

    private void OnScroll(object sender, ScrollChangedEventArgs e) => SearchSpotMoved?.Invoke(this, EventArgs.Empty);

    private void OnProjectMenu(object sender, ContextMenuEventArgs e) => ShowMenu(sender, e, ((sender as FrameworkElement)?.DataContext as ProjectViewModel)?.Path, isFolder: true);

    private void OnFolderMenu(object sender, ContextMenuEventArgs e) => ShowMenu(sender, e, ((sender as FrameworkElement)?.DataContext as QuickFolderViewModel)?.Path, isFolder: true);

    private void OnFileMenu(object sender, ContextMenuEventArgs e) => ShowMenu(sender, e, ((sender as FrameworkElement)?.DataContext as RecentFileViewModel)?.Path, isFolder: false);

    private void ShowMenu(object sender, ContextMenuEventArgs e, string? path, bool isFolder)
    {
        e.Handled = true;
        if (path is not null)
        {
            MenuPresenter.Show((UIElement)sender, ItemMenu.ForItems([new MenuTarget(path, isFolder)], Home.Actions), Home.Actions);
        }
    }
}
