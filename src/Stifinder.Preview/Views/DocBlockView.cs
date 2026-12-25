using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Stifinder.Preview.Content;
using Stifinder.Preview.Readers;

namespace Stifinder.Preview.Views;

/// <summary>Draws one block of a document. Made in code, because each kind of block looks different.</summary>
internal sealed class DocBlockView : Decorator
{
    public static readonly DependencyProperty BlockProperty = DependencyProperty.Register(
        nameof(Block), typeof(DocBlock), typeof(DocBlockView), new PropertyMetadata(null, (d, e) => ((DocBlockView)d).Child = e.NewValue is DocBlock block ? Build(block) : null));

    private static readonly Dictionary<string, string> LanguageNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["csharp"] = "cs",
        ["c#"] = "cs",
        ["javascript"] = "js",
        ["typescript"] = "ts",
        ["python"] = "py",
        ["bash"] = "sh",
        ["shell"] = "sh",
        ["console"] = "sh",
        ["powershell"] = "ps1",
        ["kotlin"] = "kt",
        ["rust"] = "rs",
        ["ruby"] = "rb",
        ["c++"] = "cpp",
        ["terraform"] = "tf",
        ["dotenv"] = "env",
    };

    public DocBlockView() => AddHandler(Hyperlink.ClickEvent, new RoutedEventHandler((_, e) =>
    {
        if (e.OriginalSource is Hyperlink { Tag: string address })
        {
            e.Handled = true;
            PreviewPane.Of(this)?.RequestLink(new Uri(address));
        }
    }));

    public DocBlock? Block
    {
        get => (DocBlock?)GetValue(BlockProperty);
        set => SetValue(BlockProperty, value);
    }

    private static FrameworkElement Build(DocBlock block) => block.Kind switch
    {
        BlockKind.Heading => Heading(block),
        BlockKind.ListItem => ListItem(block),
        BlockKind.Quote => Quote(block),
        BlockKind.Code => Code(block),
        BlockKind.Rule => Line(new Thickness(0, 12, 0, 12)),
        BlockKind.TableRow => TableRow(block),
        BlockKind.Label => Label(block),
        _ => Text(block.Spans, 14, new Thickness(0, 4, 0, 6)),
    };

    private static TextBlock Heading(DocBlock block)
    {
        var (size, top) = block.Level switch
        {
            1 => (22, 14),
            2 => (18, 16),
            3 => (15.5, 12),
            _ => (14.0, 10),
        };
        var text = Text(block.Spans, size, new Thickness(0, top, 0, 6));
        text.FontWeight = FontWeights.SemiBold;
        text.LineHeight = Math.Round(size * 1.35);
        return text;
    }

    private static Grid ListItem(DocBlock block)
    {
        var grid = new Grid { Margin = new Thickness(block.Level * 18, 2, 0, 2) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto, MinWidth = 20 });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        var marker = Text([new DocSpan(block.Marker ?? "•")], 14, new Thickness(2, 0, 8, 0));
        if (block.Marker is "☐" or "☑")
        {
            // The two boxes come from different fonts in Windows, so the icon font draws both.
            marker.Text = block.Marker == "☐" ? "\uE739" : "\uE73A";
            marker.SetResourceReference(TextBlock.FontFamilyProperty, "PreviewIconFont");
            marker.Margin = new Thickness(0, 3, 8, 0);
        }

        marker.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
        var text = Text(block.Spans, 14, default);
        Grid.SetColumn(text, 1);
        grid.Children.Add(marker);
        grid.Children.Add(text);
        return grid;
    }

    private static Border Quote(DocBlock block)
    {
        var text = Text(block.Spans, 14, default);
        text.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
        var border = new Border { Child = text, BorderThickness = new Thickness(3, 0, 0, 0), Padding = new Thickness(12, 2, 0, 2), Margin = new Thickness(0, 6, 0, 8) };
        border.SetResourceReference(Border.BorderBrushProperty, "AccentFillColorDefaultBrush");
        return border;
    }

    private static Border Code(DocBlock block)
    {
        var name = block.Marker ?? "";
        var language = Languages.ForExtension(LanguageNames.GetValueOrDefault(name, name.ToLowerInvariant()));
        var text = new TextBlock { FontSize = 12.5, LineHeight = 19, TextWrapping = TextWrapping.Wrap };
        text.SetResourceReference(TextBlock.FontFamilyProperty, "PreviewCodeFont");
        var isFirst = true;
        foreach (var line in CodeLines.From(string.Concat(block.Spans.Select(span => span.Text)), language))
        {
            if (!isFirst && line.Number > 0)
            {
                text.Inlines.Add(new LineBreak());
            }

            isFirst = false;
            CodeText.AddLine(text.Inlines, line);
        }

        var border = new Border { Child = text, CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 9, 12, 10), Margin = new Thickness(0, 6, 0, 10) };
        border.SetResourceReference(Border.BackgroundProperty, "SubtleFillColorSecondaryBrush");
        return border;
    }

    private static Border TableRow(DocBlock block)
    {
        var grid = new Grid();
        foreach (var cell in block.Cells ?? [])
        {
            var text = Text(cell, 13, new Thickness(0, 6, 12, 7));
            text.FontWeight = block.IsTableHead ? FontWeights.SemiBold : FontWeights.Normal;
            text.LineHeight = 18;
            Grid.SetColumn(text, grid.ColumnDefinitions.Count);
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.Children.Add(text);
        }

        var border = new Border { Child = grid, BorderThickness = new Thickness(0, 0, 0, 1) };
        border.SetResourceReference(Border.BorderBrushProperty, "DividerStrokeColorDefaultBrush");
        return border;
    }

    /// <summary>With a line over it, except for the first.</summary>
    private static StackPanel Label(DocBlock block)
    {
        var text = Text(block.Spans, 12, new Thickness(0, 0, 0, 2));
        text.FontWeight = FontWeights.SemiBold;
        text.SetResourceReference(TextBlock.ForegroundProperty, "AccentTextFillColorPrimaryBrush");
        var line = Line(new Thickness(0, 14, 0, 12));
        line.Visibility = block.Level > 0 ? Visibility.Visible : Visibility.Hidden;
        line.Margin = block.Level > 0 ? line.Margin : new Thickness(0, 4, 0, 4);
        return new StackPanel { Children = { line, text } };
    }

    private static Border Line(Thickness margin)
    {
        var line = new Border { Height = 1, Margin = margin };
        line.SetResourceReference(Border.BackgroundProperty, "DividerStrokeColorDefaultBrush");
        return line;
    }

    private static TextBlock Text(IReadOnlyList<DocSpan> spans, double size, Thickness margin)
    {
        var text = new TextBlock { FontSize = size, LineHeight = Math.Round(size * 1.5), Margin = margin, TextWrapping = TextWrapping.Wrap };
        foreach (var span in spans)
        {
            text.Inlines.Add(ToInline(span));
        }

        return text;
    }

    private static Inline ToInline(DocSpan span)
    {
        var run = new Run(span.Text);
        if (span.Style.HasFlag(SpanStyle.Bold))
        {
            run.FontWeight = FontWeights.SemiBold;
        }

        if (span.Style.HasFlag(SpanStyle.Italic))
        {
            run.FontStyle = FontStyles.Italic;
        }

        if (span.Style.HasFlag(SpanStyle.Strike))
        {
            run.TextDecorations = TextDecorations.Strikethrough;
        }

        if (span.Style.HasFlag(SpanStyle.Code))
        {
            run.SetResourceReference(TextElement.FontFamilyProperty, "PreviewCodeFont");
            run.SetResourceReference(TextElement.BackgroundProperty, "SubtleFillColorSecondaryBrush");
        }

        if (span.Link is null)
        {
            return run;
        }

        // No NavigateUri: the pane decides what a click does, and the address is shown before it.
        var link = new Hyperlink(run) { ToolTip = span.Link, Tag = span.Link, TextDecorations = null };
        link.SetResourceReference(TextElement.ForegroundProperty, "AccentTextFillColorPrimaryBrush");
        return link;
    }
}
