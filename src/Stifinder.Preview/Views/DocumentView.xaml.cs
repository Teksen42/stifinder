using System.Windows.Controls;
using Stifinder.Preview.Content;

namespace Stifinder.Preview.Views;

internal sealed partial class DocumentView : UserControl
{
    public DocumentView(DocumentContent content)
    {
        InitializeComponent();
        Blocks.ItemsSource = content.Blocks;
    }
}
