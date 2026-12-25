using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Stifinder.Preview.Views;

/// <summary>A folder path on one line. When it is too long the start is left out, because the end is what tells them apart.</summary>
internal sealed class PathText : Decorator
{
    public static readonly DependencyProperty FullPathProperty = DependencyProperty.Register(
        nameof(FullPath), typeof(string), typeof(PathText), new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsMeasure));

    private readonly TextBlock _text = new() { TextTrimming = TextTrimming.CharacterEllipsis };

    public PathText() => Child = _text;

    public string FullPath
    {
        get => (string)GetValue(FullPathProperty);
        set => SetValue(FullPathProperty, value);
    }

    /// <summary>The longest end of the path that fits, or the last folder when nothing does.</summary>
    public static string Shorten(string path, Func<string, bool> fits)
    {
        if (fits(path))
        {
            return path;
        }

        for (var at = path.IndexOf('\\', StringComparison.Ordinal); at >= 0; at = path.IndexOf('\\', at + 1))
        {
            var end = path[at..];
            if (end.Trim('\\').Length > 0 && (fits("…" + end) || path.IndexOf('\\', at + 1) < 0))
            {
                return "…" + end;
            }
        }

        return Path.GetFileName(path) is { Length: > 0 } name ? name : path;
    }

    protected override Size MeasureOverride(Size constraint)
    {
        var typeface = new Typeface(_text.FontFamily, _text.FontStyle, _text.FontWeight, _text.FontStretch);
        var pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var text = Shorten(FullPath, candidate =>
            new FormattedText(candidate, CultureInfo.CurrentUICulture, FlowDirection, typeface, _text.FontSize, Brushes.Black, pixelsPerDip).Width <= constraint.Width);
        if (_text.Text != text)
        {
            _text.Text = text;
        }

        return base.MeasureOverride(constraint);
    }
}
