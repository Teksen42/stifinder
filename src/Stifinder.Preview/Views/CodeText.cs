using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using Stifinder.Preview.Content;

namespace Stifinder.Preview.Views;

/// <summary>A line of text with its words coloured. The colours follow the theme while it is on screen.</summary>
internal sealed class CodeText : TextBlock
{
    public static readonly DependencyProperty LineProperty = DependencyProperty.Register(
        nameof(Line), typeof(CodeLine), typeof(CodeText), new PropertyMetadata(null, (d, e) => ((CodeText)d).Build((CodeLine?)e.NewValue)));

    public CodeLine? Line
    {
        get => (CodeLine?)GetValue(LineProperty);
        set => SetValue(LineProperty, value);
    }

    public static void AddLine(InlineCollection inlines, CodeLine line)
    {
        var at = 0;
        foreach (var token in line.Tokens)
        {
            if (token.Start > at)
            {
                inlines.Add(new Run(line.Text[at..token.Start]));
            }

            var run = new Run(line.Text.Substring(token.Start, token.Length));
            run.SetResourceReference(TextElement.ForegroundProperty, token.Kind switch
            {
                TokenKind.Keyword => PreviewResources.Keyword,
                TokenKind.Text => PreviewResources.CodeString,
                TokenKind.Comment => PreviewResources.Comment,
                TokenKind.Number => PreviewResources.CodeNumber,
                _ => PreviewResources.CodeName,
            });
            inlines.Add(run);
            at = token.Start + token.Length;
        }

        if (at < line.Text.Length)
        {
            inlines.Add(new Run(line.Text[at..]));
        }
    }

    private void Build(CodeLine? line)
    {
        Inlines.Clear();
        if (line is null)
        {
            return;
        }

        if (line.Tokens.Count == 0)
        {
            Text = line.Text;
            return;
        }

        AddLine(Inlines, line);
    }
}
