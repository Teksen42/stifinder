using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Stifinder.Preview.Content;

namespace Stifinder.Preview.Views;

internal sealed partial class TextView : UserControl
{
    public static readonly DependencyProperty NumberWidthProperty = DependencyProperty.Register(
        nameof(NumberWidth), typeof(GridLength), typeof(TextView), new PropertyMetadata(new GridLength(14)));

    private readonly double _numbersNeed;

    public TextView(TextContent content)
    {
        InitializeComponent();
        if (content.IsCode)
        {
            SetResourceReference(FontFamilyProperty, "PreviewCodeFont");
            FontSize = 12.5;
            var digits = content.Lines.Count.ToString(CultureInfo.InvariantCulture).Length;
            _numbersNeed = (Math.Max(digits, 2) * 7.5) + 28;
        }
        else
        {
            FontSize = 14;
        }

        Rows.ItemTemplate = (DataTemplate)Resources[content.IsCode ? "CodeRow" : "TextRow"];
        Rows.ItemsSource = content.Lines;
        SizeChanged += (_, e) =>
        {
            // In a narrow pane the room is better spent on the code.
            var hasRoom = _numbersNeed > 0 && e.NewSize.Width >= 460;
            NumberWidth = new GridLength(hasRoom ? _numbersNeed : 14);
        };
    }

    public GridLength NumberWidth
    {
        get => (GridLength)GetValue(NumberWidthProperty);
        set => SetValue(NumberWidthProperty, value);
    }
}
