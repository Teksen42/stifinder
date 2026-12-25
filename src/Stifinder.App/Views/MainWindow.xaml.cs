using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;
using Stifinder.App.Controls;
using Stifinder.App.Navigation;
using Stifinder.App.Platform;
using Stifinder.App.Shell;
using Stifinder.App.Theme;
using Stifinder.App.ViewModels;
using Page = Stifinder.App.Navigation.Page;

namespace Stifinder.App.Views;

internal sealed partial class MainWindow : Window
{
    /// <summary>1 when the search field is on the front page and 0 when it is in the title bar.</summary>
    private static readonly DependencyProperty HeroProperty = DependencyProperty.Register(
        "Hero", typeof(double), typeof(MainWindow), new PropertyMetadata(1.0, (d, _) => ((MainWindow)d).PlaceSearch()));

    private readonly MainViewModel _main;
    private readonly UiStateStore _state;
    private readonly WindowPlacement _placement;
    private readonly TranslateTransform _searchPlace = new();
    private Rect _heroPlace;
    private CaptionHit? _captionHit;
    private IInputElement? _beforeQuick;
    private double _textSize = TextSize.Wanted();

    public MainWindow(MainViewModel main, UiStateStore state)
    {
        _main = main;
        _state = state;
        _placement = new WindowPlacement(this, state);
        InitializeComponent();
        DataContext = main;
        Search.RenderTransform = _searchPlace;
        Light = new CursorLight(Root);
        SourceInitialized += OnSourceInitialized;
        StateChanged += (_, _) => OnStateChanged();
        SizeChanged += (_, _) => Fit();
        Activated += (_, _) => OnActivated();
        PreviewKeyDown += OnPreviewKeyDown;
        KeyDown += OnKeyDown;
        PreviewMouseDown += OnMouseButton;
        HomePage.SearchSpotMoved += (_, _) => PlaceSearch();
        HomePage.LayoutUpdated += (_, _) => PlaceSearch();
        DockSpot.SizeChanged += (_, _) => PlaceSearch();
        main.PropertyChanged += OnMainChanged;
        main.Preview.PropertyChanged += OnPreviewChanged;
        main.SearchFocusRequested += (_, _) => Search.FocusText(selectAll: true);
        ThemeManager.Changed += OnThemeChanged;
        CaretRest.Watch(this);
        Loaded += (_, _) => Search.FocusText(selectAll: false);
    }

    public CursorLight Light { get; }

    /// <summary>True lets the window close for good; otherwise closing hides it in the tray.</summary>
    public bool IsClosingForGood { get; set; }

    public event EventHandler? HideRequested;

    public void BringToFront(bool focusSearch)
    {
        Show();
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        if (ShowActivated)
        {
            Activate();
            ForegroundWindow.Bring(new WindowInteropHelper(this).Handle);
        }

        if (focusSearch)
        {
            Search.FocusText(selectAll: true);
        }
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        _placement.Save();
        if (!IsClosingForGood)
        {
            e.Cancel = true;

            // Afterwards, because the answer may be to close for good, and a window cannot be closed while it is closing.
            Dispatcher.InvokeAsync(() => HideRequested?.Invoke(this, EventArgs.Empty));
        }

        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        ThemeManager.Changed -= OnThemeChanged;
        _main.PropertyChanged -= OnMainChanged;
        _main.Preview.PropertyChanged -= OnPreviewChanged;
        base.OnClosed(e);
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        var handle = new WindowInteropHelper(this).Handle;
        _main.Handle = handle;
        WindowFrame.RemoveSystemButtons(handle);
        _captionHit = new CaptionHit(this, MaximizeButton);
        HwndSource.FromHwnd(handle)!.AddHook(_captionHit.Hook);
        OnThemeChanged(null, EventArgs.Empty);
        _placement.Restore();
    }

    private void OnThemeChanged(object? sender, EventArgs e)
    {
        // Started in the background, the window has no frame to colour before it is shown the first time.
        if (new WindowInteropHelper(this).Handle != 0)
        {
            Root.SetResourceReference(BackgroundProperty, WindowFrame.ApplyBackdrop(this) ? "PaperTint" : "Paper");
        }
    }

    private void OnStateChanged()
    {
        // A maximized window reaches a little outside the screen, so the content is drawn in by the same amount.
        Root.Margin = WindowState == WindowState.Maximized ? WindowFrame.MaximizedOverhang(this) : default;
        MaximizeButton.Content = WindowState == WindowState.Maximized ? "\uE923" : "\uE922";
        System.Windows.Automation.AutomationProperties.SetName(MaximizeButton, WindowState == WindowState.Maximized ? "Gendan" : "Maksimer");
    }

    private void OnMainChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(MainViewModel.Page))
        {
            return;
        }

        var isHome = _main.Page == Page.Home;
        Motion.To(this, HeroProperty, isHome ? 1 : 0, 220);
        Motion.To(Map, OpacityProperty, isHome ? 1 : 0, 220);

        // Whoever types in the search field keeps the focus. Everyone else gets it where the page begins.
        if (Search.IsKeyboardFocusWithin && _main.Page is (Page.Search or Page.Home))
        {
            return;
        }

        Dispatcher.InvokeAsync(
            () =>
            {
                switch (_main.Page)
                {
                    case Page.Home or Page.Search:
                        Search.FocusText(selectAll: false);
                        break;
                    case Page.Folder:
                        break; // the list takes it when the files are there
                    default:
                        Pages.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
                        break;
                }
            },
            DispatcherPriority.Loaded);
    }

    private void OnPreviewChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(PreviewViewModel.IsQuickOpen))
        {
            return;
        }

        if (_main.Preview.IsQuickOpen)
        {
            _beforeQuick = Keyboard.FocusedElement;
        }
        else if (Quick.IsKeyboardFocusWithin)
        {
            // Whoever pressed a button in the quick look gets back to the list.
            Keyboard.Focus(_beforeQuick);
        }
    }

    /// <summary>Lets the search field slide between its place on the front page and the title bar, also while the page is scrolled.</summary>
    private void PlaceSearch()
    {
        if (!DockSpot.IsLoaded || DockSpot.ActualWidth <= 0)
        {
            return;
        }

        var dock = new Rect(DockSpot.TranslatePoint(default, Root), DockSpot.RenderSize);
        _heroPlace = HomePage.SpotIn(Root) ?? _heroPlace;
        var hero = (double)GetValue(HeroProperty);
        if (_heroPlace.Width <= 0)
        {
            hero = 0;
        }
        else
        {
            hero *= Math.Clamp(1 - (HomePage.Scrolled / Math.Max(1, _heroPlace.Y - dock.Y)), 0, 1);
        }

        var width = Mix(dock.Width, _heroPlace.Width, hero);
        var height = Mix(dock.Height, _heroPlace.Height, hero);
        _searchPlace.X = Math.Round(Mix(dock.X, _heroPlace.X, hero));
        _searchPlace.Y = Math.Round(Mix(dock.Y, _heroPlace.Y, hero));
        Search.SetSize(hero, Math.Round(width), Math.Round(height));

        static double Mix(double from, double to, double share) => from + ((to - from) * share);
    }

    /// <summary>Whoever has just asked Windows for bigger text comes back from another window.</summary>
    private void OnActivated()
    {
        if (_textSize != TextSize.Wanted())
        {
            _textSize = TextSize.Wanted();
            Fit();
        }
    }

    /// <summary>The width as the content sees it. With bigger text there is room for less.</summary>
    private double InnerWidth => ActualWidth / TextSize.Current;

    private void Fit()
    {
        TextSize.Use(TextSize.Fit(_textSize, RenderSize, new Size(MinWidth, MinHeight)));
        WindowChrome.GetWindowChrome(this).CaptionHeight = 52 * TextSize.Current;
        SideColumn.Width = new GridLength(InnerWidth < 1000 ? 188 : 222);
        var room = InnerWidth - SideColumn.Width.Value;
        _main.Preview.HasRoom = room >= 820;
        PreviewPanel.Width = PreviewWidth(_state.Current.PreviewWidth ?? room * 0.31);
        PlaceSearch();
    }

    /// <summary>The list keeps at least 460, so its names can still be read.</summary>
    private double PreviewWidth(double wanted) => Math.Clamp(wanted, 260, Math.Max(260, Math.Min(620, InnerWidth - SideColumn.Width.Value - 460)));

    private void OnPreviewResize(object sender, DragDeltaEventArgs e) => PreviewPanel.Width = PreviewWidth(PreviewPanel.Width - e.HorizontalChange);

    private void OnPreviewResized(object sender, DragCompletedEventArgs e) => _state.Change(state => state with { PreviewWidth = PreviewPanel.Width });

    /// <summary>A click beside the card closes the quick look.</summary>
    private void OnQuickBackground(object sender, MouseButtonEventArgs e)
    {
        if (ReferenceEquals(e.OriginalSource, Quick))
        {
            _main.Preview.CloseQuick();
        }

        e.Handled = true;
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        var (key, modifiers) = (e.Key == Key.System ? e.SystemKey : e.Key, Keyboard.Modifiers);
        switch (key)
        {
            case Key.Space when _main.Preview.IsQuickOpen && modifiers == ModifierKeys.None && !(Quick.IsKeyboardFocusWithin && Keyboard.FocusedElement is ButtonBase):
                _main.Preview.CloseQuick();
                break;
            case Key.F2 when _main.Preview.IsQuickOpen:
                _main.Preview.CloseQuick(); // the name is written in the list
                return;
            case Key.Tab when _main.Preview.IsQuickOpen && !Quick.IsKeyboardFocusWithin:
                Quick.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
                break;
            case Key.Tab when modifiers == ModifierKeys.None && ReferenceEquals(Keyboard.FocusedElement, this):
                // What had the keyboard has gone, like a folder taken out of the settings. Begin on the page and not in the title bar.
                if (!Pages.MoveFocus(new TraversalRequest(FocusNavigationDirection.First)))
                {
                    return;
                }

                break;
            case Key.F or Key.K or Key.E when modifiers == ModifierKeys.Control:
                Search.FocusText(selectAll: true);
                break;
            case Key.F4 when modifiers == ModifierKeys.Alt:
                Close();
                break;
            case Key.F5 when _main.Page == Page.Folder:
                _main.Folder.RefreshCommand.Execute(null);
                break;
            case Key.N when modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && _main.Page == Page.Folder:
                _main.Folder.NewFolderCommand.Execute(null);
                break;
            case Key.C when modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && _main.Page == Page.Folder && _main.Folder.Selection.Count > 0:
                _main.Actions.CopyPaths([.. _main.Folder.Selection.Select(item => item.Path)]);
                break;
            case Key.H when modifiers == ModifierKeys.Control && _main.Page == Page.Folder:
                _main.Folder.ShowHidden = !_main.Folder.ShowHidden;
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    /// <summary>Keys that a text field or a list may use first.</summary>
    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            _main.Escape();
            e.Handled = true;
        }
        else if (e.Key == Key.Back && Keyboard.FocusedElement is not TextBox and not PasswordBox)
        {
            _main.BackCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnMouseButton(object sender, MouseButtonEventArgs e)
    {
        var command = e.ChangedButton switch
        {
            MouseButton.XButton1 => _main.BackCommand,
            MouseButton.XButton2 => _main.ForwardCommand,
            _ => null,
        };
        if (command?.CanExecute(null) == true)
        {
            command.Execute(null);
            e.Handled = true;
        }
    }

    private void OnMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnMaximize(object sender, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
