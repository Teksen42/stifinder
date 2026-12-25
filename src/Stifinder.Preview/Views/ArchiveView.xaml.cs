using System.Windows.Controls;
using Stifinder.Preview.Content;

namespace Stifinder.Preview.Views;

internal sealed partial class ArchiveView : UserControl
{
    public ArchiveView(ArchiveContent content)
    {
        InitializeComponent();

        // Folders are only shown when they are empty; the rest can be read from the files in them.
        var files = content.Items.Where(item => !item.IsFolder).ToList();
        Rows.ItemsSource = (files.Count > 0 ? files : content.Items).Select(item => new ArchiveRow(item)).ToList();
    }
}
