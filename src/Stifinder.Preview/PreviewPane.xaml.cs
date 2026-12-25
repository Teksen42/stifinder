using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Stifinder.Core.Drawing;
using Stifinder.Core.Indexing;
using Stifinder.Core.Model;
using Stifinder.Preview.Content;
using Stifinder.Preview.Files;
using Stifinder.Preview.Views;

namespace Stifinder.Preview;

/// <summary>
/// Shows the file or folder at <see cref="Path"/>: a picture, pages, text or a table, with the facts below. Reads off
/// the UI thread, never locks a file, never fetches one from OneDrive and never runs anything in it.
/// </summary>
[SuppressMessage("Design", "CA1001", Justification = "A control is not disposed. The drawing process is closed when it leaves the window, and by Windows when the program ends.")]
public sealed partial class PreviewPane : UserControl, IPreviewScreen
{
    public static readonly DependencyProperty PathProperty = DependencyProperty.Register(
        nameof(Path), typeof(string), typeof(PreviewPane), new PropertyMetadata(null, (d, _) => ((PreviewPane)d).Restart()));

    public static readonly DependencyProperty OpenCommandProperty = DependencyProperty.Register(
        nameof(OpenCommand), typeof(ICommand), typeof(PreviewPane));

    public static readonly RoutedEvent OpenRequestedEvent = EventManager.RegisterRoutedEvent(
        nameof(OpenRequested), RoutingStrategy.Bubble, typeof(EventHandler<OpenRequestedEventArgs>), typeof(PreviewPane));

    public static readonly RoutedEvent LinkRequestedEvent = EventManager.RegisterRoutedEvent(
        nameof(LinkRequested), RoutingStrategy.Bubble, typeof(EventHandler<LinkRequestedEventArgs>), typeof(PreviewPane));

    private static readonly DependencyProperty TextProbeProperty = DependencyProperty.Register(
        "TextProbe", typeof(Brush), typeof(PreviewPane), new PropertyMetadata(null, (d, e) => Palette.Apply((PreviewPane)d, e.NewValue as Brush)));

    private const double WideFrom = 560;

    private readonly PreviewLoader _loader;
    private readonly PreviewSession _session;
    private CancellationTokenSource _sharpening = new();
    private readonly DispatcherTimer _resized = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private readonly DispatcherTimer _copied = new() { Interval = TimeSpan.FromSeconds(1.6) };

    // Read by the loader on another thread, and always replaced as a whole.
    private volatile PreviewSize _room = new(800, 800);
    private bool? _isWide;
    private string? _shownPath;
    private (BitmapSource? Icon, BitmapSource? Glow) _glowingIcon;
    private PreviewItem? _item;

    public PreviewPane()
        : this(new DiskFiles(), PreviewSessionTiming.Usual, DrawingLimits.Usual)
    {
    }

    internal PreviewPane(IPreviewFiles files, PreviewSessionTiming timing, DrawingLimits limits)
    {
        Drawing = new DrawingHost(ReadingWorker.ProgramForThisProcess(), limits);
        _loader = new PreviewLoader(files, Drawing);
        _session = new PreviewSession(files, (item, token) => _loader.LoadAsync(item, _room, token), this, timing);
        InitializeComponent();
        SetResourceReference(TextProbeProperty, "TextFillColorPrimaryBrush");
        Palette.Apply(this, Foreground);
        _resized.Tick += (_, _) => Sharpen();
        _copied.Tick += (_, _) => ShowCopied(false);
        IsVisibleChanged += (_, _) => OnVisibleChanged();
        SizeChanged += (_, e) => OnSizeChanged(e.NewSize);
        Unloaded += (_, _) => OnUnloaded();
    }

    /// <summary>The file or folder to show, as a full path. Null or empty shows nothing.</summary>
    public string? Path
    {
        get => (string?)GetValue(PathProperty);
        set => SetValue(PathProperty, value);
    }

    /// <summary>Runs with the path when the user presses "Åbn", next to <see cref="OpenRequested"/>. Use one of them.</summary>
    public ICommand? OpenCommand
    {
        get => (ICommand?)GetValue(OpenCommandProperty);
        set => SetValue(OpenCommandProperty, value);
    }

    public event EventHandler<OpenRequestedEventArgs> OpenRequested
    {
        add => AddHandler(OpenRequestedEvent, value);
        remove => RemoveHandler(OpenRequestedEvent, value);
    }

    public event EventHandler<LinkRequestedEventArgs> LinkRequested
    {
        add => AddHandler(LinkRequestedEvent, value);
        remove => RemoveHandler(LinkRequestedEvent, value);
    }

    /// <summary>Puts text on the clipboard. Replaced in tests, so they leave the user's clipboard alone.</summary>
    internal Action<string> Copy { get; set; } = text => Clipboard.SetDataObject(text, copy: true);

    /// <summary>The task of the file that is being shown, for tests.</summary>
    internal Task Loading { get; private set; } = Task.CompletedTask;

    /// <summary>The process that draws for this pane. Started the first time there is something to draw.</summary>
    internal DrawingHost Drawing { get; }

    /// <summary>Reads the file again. Call it when the file has changed on disk.</summary>
    public void Refresh() => Start();

    /// <summary>
    /// Stops sound and video. They are the only thing that holds a file open, so call this before renaming, moving
    /// or deleting the file that is shown.
    /// </summary>
    public void Release()
    {
        foreach (var media in ContentHost.Children.OfType<MediaView>())
        {
            media.Stop();
        }
    }

    internal static PreviewPane? Of(DependencyObject? element)
    {
        while (element is not (null or PreviewPane))
        {
            element = VisualTreeHelper.GetParent(element);
        }

        return element as PreviewPane;
    }

    internal void RequestOpen()
    {
        if (_item is not { } item)
        {
            return;
        }

        Release();
        RaiseEvent(new OpenRequestedEventArgs(OpenRequestedEvent, item.Path));
        if (OpenCommand?.CanExecute(item.Path) == true)
        {
            OpenCommand.Execute(item.Path);
        }
    }

    internal void RequestLink(Uri address)
    {
        var request = new LinkRequestedEventArgs(LinkRequestedEvent, address);
        RaiseEvent(request);
        if (!request.Handled)
        {
            OpenLink(address);
        }
    }

    void IPreviewScreen.ShowNothing() => Clear("Vælg en fil for at se den her");

    void IPreviewScreen.ShowMessage(string message) => Clear(message);

    void IPreviewScreen.ShowWaiting(PreviewItem item)
    {
        // The icon may be what is slow.
        var icon = WindowsIcon.IfKnown(item.Extension, item.IsFolder);
        ShowItem(item, []);
        Put(new IconView(icon, "Læser filen …"), GlowOf(icon), isCut: false);
        Busy.IsIndeterminate = true;
        Busy.Visibility = Visibility.Visible;
    }

    void IPreviewScreen.Show(PreviewItem item, PreviewContent content)
    {
        ShowItem(item, content.Facts);
        var icon = WindowsIcon.For(item.Extension, item.IsFolder);
        var iconGlow = GlowOf(icon);
        var (view, light, isCut) = content switch
        {
            PictureContent c => ((UIElement)new PictureView(c.Picture), c.Glow, false),
            PdfContent c => (new PdfView(c.Pages), null, false),
            TextContent c => (new TextView(c), null, c.IsCut),
            DocumentContent c => (new DocumentView(c), null, c.IsCut),
            TableContent c => (new TableView(c), null, c.Sheets.Any(sheet => sheet.IsCut)),
            ArchiveContent c => (new ArchiveView(c), null, c.IsCut),
            FolderContent c => (new FolderView(icon, c.Summary, DateTime.Now), iconGlow, false),
            MediaContent c => (new MediaView(c, item.Name, icon), c.Glow ?? iconGlow, false),
            CloudContent c => (IconView.ForCloud(icon, c.Message, item.IsFolder), iconGlow, false),
            IconContent c => (new IconView(icon, c.Message), iconGlow, false),
            _ => (new IconView(icon, null), iconGlow, false),
        };
        Put(view, light, isCut);
        Busy.IsIndeterminate = false;
        Busy.Visibility = Visibility.Collapsed;
    }

    private void Restart()
    {
        // Nothing is read for a pane nobody can see.
        if (IsVisible)
        {
            Start();
        }
    }

    private void Start()
    {
        _sharpening.Cancel();
        Loading = _session.ShowAsync(Path);
    }

    private void OnVisibleChanged()
    {
        if (!IsVisible)
        {
            Release();
            _sharpening.Cancel();
            _session.Stop();
            Drawing.IsShowing = false;
            return;
        }

        Drawing.IsShowing = ContentHost.Children.OfType<UIElement>().Any(IsDrawnAgain);

        // The file from last time is only left on screen while it is read again. Another one must not show even briefly.
        if (_shownPath != Path)
        {
            Clear("");
        }

        Start();
    }

    /// <summary>The next page, or the same picture for a larger window, must not wait for a process to start.</summary>
    private static bool IsDrawnAgain(UIElement view) => view is PdfView or PictureView;

    private void OnUnloaded()
    {
        Release();
        _session.Stop();
        Drawing.IsShowing = false;
        Drawing.Close();
    }

    private void OnSizeChanged(Size size)
    {
        Arrange(size.Width >= WideFrom);
        if (Filled.Visibility != Visibility.Visible)
        {
            // The first picture is read before the stage has ever been laid out.
            SetRoom(size.Width, size.Height * 0.8);
        }
    }

    private void SetRoom(double width, double height)
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        _room = new PreviewSize((int)(width * dpi.DpiScaleX), (int)(height * dpi.DpiScaleY));
    }

    private void Clear(string text)
    {
        _item = null;
        _shownPath = null;
        NothingText.Text = text;
        Nothing.Visibility = Visibility.Visible;
        Filled.Visibility = Visibility.Collapsed;
        Release();
        Drawing.IsShowing = false;
        ContentHost.Children.Clear();
        GlowHost.Children.Clear();
    }

    private void ShowItem(PreviewItem item, IReadOnlyList<Fact> more)
    {
        _item = item;
        _shownPath = Path;
        Nothing.Visibility = Visibility.Collapsed;
        Filled.Visibility = Visibility.Visible;
        FileName.Text = item.Name;
        FileName.ToolTip = item.Name;
        FileType.Text = DanishText.Type(item.Extension, item.Kind) + (item.IsFolder ? "" : " · " + DanishText.Size(item.Size));
        Folder.FullPath = item.Directory;
        Folder.ToolTip = item.Path;
        var now = DateTime.Now;
        Facts.ItemsSource = (IReadOnlyList<Fact>)[.. more, new Fact("Ændret", DanishText.Time(item.Modified, now)), new Fact("Oprettet", DanishText.Time(item.Created, now))];
        ShowCopied(false);
    }

    private BitmapSource? GlowOf(BitmapSource? icon)
    {
        if (!ReferenceEquals(icon, _glowingIcon.Icon))
        {
            _glowingIcon = (icon, Readers.Glow.Of(icon));
        }

        return _glowingIcon.Glow;
    }

    private void Put(UIElement view, BitmapSource? glow, bool isCut)
    {
        Release();
        Drawing.IsShowing = IsDrawnAgain(view);
        Motion.Swap(ContentHost, view);
        CutNote.Visibility = isCut ? Visibility.Visible : Visibility.Collapsed;
        Image? light = null;
        if (glow is not null)
        {
            // An icon only gives a hint of colour. A picture may fill the room.
            light = new Image { Source = glow, Stretch = Stretch.Fill, Opacity = view is PictureView ? 1 : 0.6 };
            RenderOptions.SetBitmapScalingMode(light, BitmapScalingMode.HighQuality);
        }

        Motion.Swap(GlowHost, light);
    }

    private void Arrange(bool isWide)
    {
        if (_isWide == isWide)
        {
            return;
        }

        _isWide = isWide;
        Facts.ItemsPanel = (ItemsPanelTemplate)Resources[isWide ? "FactColumns" : "FactRows"];
        Facts.ItemTemplate = (DataTemplate)Resources[isWide ? "FactColumn" : "FactRow"];
        Facts.MinHeight = isWide ? 0 : 88;
        FileName.FontSize = isWide ? 18 : 14;
        FileName.LineHeight = isWide ? 25 : 20;
        FileName.MaxHeight = FileName.LineHeight * 2;
    }

    private void OnStageSizeChanged(object sender, SizeChangedEventArgs e)
    {
        var (width, height) = (StageInside.ActualWidth, StageInside.ActualHeight);
        StageInside.Clip = new RectangleGeometry(new Rect(0, 0, width, height), 11, 11);
        SetRoom(width, height);
        _resized.Stop();
        _resized.Start();
    }

    /// <summary>A picture that was read for a small pane is read again when the pane has become larger.</summary>
    private async void Sharpen()
    {
        _resized.Stop();
        if (_item is not { } item || ContentHost.Children.OfType<PictureView>().LastOrDefault() is not { } view || !view.WantsSharper(_room))
        {
            return;
        }

        _sharpening.Cancel();
        var (room, wanted) = (_room, _sharpening = new CancellationTokenSource());
        try
        {
            var sharper = await Task.Run(() => _loader.ReadPictureAsync(item, room, wanted.Token));
            if (ReferenceEquals(item, _item))
            {
                view.Replace(sharper.Picture.Image);
            }
        }
        catch (Exception)
        {
            // The picture that is there already is good enough.
        }
    }

    private void OnOpen(object sender, RoutedEventArgs e) => RequestOpen();

    private void OnCopyPath(object sender, RoutedEventArgs e)
    {
        if (_item is not { } item)
        {
            return;
        }

        try
        {
            Copy(item.Path);
            ShowCopied(true);
        }
        catch (ExternalException)
        {
            // Another program has the clipboard right now.
            CopyText.Text = "Prøv igen";
        }

        _copied.Stop();
        _copied.Start();
    }

    private void ShowCopied(bool isCopied)
    {
        _copied.Stop();
        CopyText.Text = isCopied ? "Kopieret" : "Kopiér sti";
        CopyGlyph.Text = isCopied ? "\uE73E" : "\uE8C8";
    }

    private static void OpenLink(Uri requested)
    {
        if (Readers.WebAddress.Of(requested.AbsoluteUri) is not { } address)
        {
            return;
        }

        try
        {
            using var browser = Process.Start(new ProcessStartInfo(address) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or InvalidOperationException)
        {
            // Windows has no browser to open it in, and says so itself.
        }
    }
}
