using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Stifinder.Core.Model;

namespace Stifinder.App.Controls;

/// <summary>A line of text where the words that were searched for stand out.</summary>
internal sealed class HighlightText : TextBlock
{
    public static readonly DependencyProperty SourceTextProperty = DependencyProperty.Register(
        nameof(SourceText), typeof(string), typeof(HighlightText), new PropertyMetadata(null, (d, _) => ((HighlightText)d).Build()));

    public static readonly DependencyProperty SpansProperty = DependencyProperty.Register(
        nameof(Spans), typeof(IReadOnlyList<TextSpan>), typeof(HighlightText), new PropertyMetadata(null, (d, _) => ((HighlightText)d).Build()));

    public static readonly DependencyProperty MarkProperty = DependencyProperty.Register(
        nameof(Mark), typeof(Brush), typeof(HighlightText), new PropertyMetadata(null, (d, _) => ((HighlightText)d).Build()));

    public HighlightText() => SetResourceReference(MarkProperty, "Accent");

    public string? SourceText
    {
        get => (string?)GetValue(SourceTextProperty);
        set => SetValue(SourceTextProperty, value);
    }

    public IReadOnlyList<TextSpan>? Spans
    {
        get => (IReadOnlyList<TextSpan>?)GetValue(SpansProperty);
        set => SetValue(SpansProperty, value);
    }

    public Brush? Mark
    {
        get => (Brush?)GetValue(MarkProperty);
        set => SetValue(MarkProperty, value);
    }

    private void Build()
    {
        Inlines.Clear();
        if (SourceText is not { Length: > 0 } text)
        {
            return;
        }

        var at = 0;
        foreach (var span in (Spans ?? []).OrderBy(span => span.Start))
        {
            // A snippet and its places come from outside; a wrong place must not take the list down.
            if (span.Length <= 0 || span.Start < at || span.Start + span.Length > text.Length)
            {
                continue;
            }

            if (span.Start > at)
            {
                Inlines.Add(new Run(text[at..span.Start]));
            }

            at = span.Start + span.Length;
            Inlines.Add(new Run(text[span.Start..at]) { Foreground = Mark, FontWeight = FontWeights.SemiBold });
        }

        if (at < text.Length)
        {
            Inlines.Add(new Run(text[at..]));
        }
    }
}
