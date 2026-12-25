using System.Windows;
using System.Windows.Media;
using Stifinder.App.Platform;

namespace Stifinder.App.Controls;

/// <summary>Shows Windows' own icon for a file. The icon is found on another thread, so scrolling is never held up.</summary>
internal sealed class FileIcon : FrameworkElement
{
    public static readonly DependencyProperty PathProperty = Register<string?>(nameof(Path), null);
    public static readonly DependencyProperty IsFolderProperty = Register(nameof(IsFolder), false);
    public static readonly DependencyProperty IsProgramProperty = Register(nameof(IsProgram), false);
    private static readonly TimeSpan Patience = TimeSpan.FromMilliseconds(250);
    private ImageSource? _icon;
    private IconRequest _wanted;
    private bool _isLate;

    public FileIcon()
    {
        SnapsToDevicePixels = true;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
    }

    /// <summary>Set once when the program starts.</summary>
    public static IFileIcons? Icons { get; set; }

    public string? Path
    {
        get => (string?)GetValue(PathProperty);
        set => SetValue(PathProperty, value);
    }

    public bool IsFolder
    {
        get => (bool)GetValue(IsFolderProperty);
        set => SetValue(IsFolderProperty, value);
    }

    public bool IsProgram
    {
        get => (bool)GetValue(IsProgramProperty);
        set => SetValue(IsProgramProperty, value);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        Update();
        if (_icon is not null)
        {
            drawingContext.DrawImage(_icon, new Rect(RenderSize));
        }
        else if (_isLate && TryFindResource("Hover") is Brush quiet)
        {
            // A quiet shape instead of a hole in the row.
            var area = new Rect(RenderSize);
            area.Inflate(-area.Width * 0.12, -area.Height * 0.12);
            drawingContext.DrawRoundedRectangle(quiet, null, area, area.Width * 0.2, area.Width * 0.2);
        }
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        InvalidateVisual();
    }

    private static DependencyProperty Register<T>(string name, T otherwise) => DependencyProperty.Register(
        name, typeof(T), typeof(FileIcon), new FrameworkPropertyMetadata(otherwise, FrameworkPropertyMetadataOptions.AffectsRender));

    private void Update()
    {
        if (Icons is not { } icons || string.IsNullOrEmpty(Path) || ActualWidth <= 0)
        {
            _icon = null;
            _wanted = default;
            _isLate = false;
            return;
        }

        var pixels = (int)Math.Ceiling(ActualWidth * VisualTreeHelper.GetDpi(this).DpiScaleX);
        var request = new IconRequest(Path, IsProgram ? IconSubject.Program : IsFolder ? IconSubject.Folder : IconSubject.File, pixels);
        if (request == _wanted)
        {
            return;
        }

        _wanted = request;
        _isLate = false;
        _icon = icons.TryGet(request);
        if (_icon is null)
        {
            _ = NoticeWhenLateAsync(request);
            icons.Find(request, () => _wanted == request, icon => Dispatcher.InvokeAsync(() =>
            {
                if (_wanted == request)
                {
                    _icon = icon;
                    InvalidateVisual();
                }
            }));
        }
    }

    private async Task NoticeWhenLateAsync(IconRequest request)
    {
        await Task.Delay(Patience);
        if (_wanted == request && _icon is null)
        {
            _isLate = true;
            InvalidateVisual();
        }
    }
}
