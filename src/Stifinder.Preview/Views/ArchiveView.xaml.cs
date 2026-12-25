using System.IO;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using Stifinder.Preview.Content;
using Stifinder.Preview.Files;
using Stifinder.Preview.Readers;

namespace Stifinder.Preview.Views;

internal sealed partial class ArchiveView : UserControl
{
    public ArchiveView(ArchiveContent content)
    {
        InitializeComponent();

        // Folders are only shown when they are empty; the rest can be read from the files in them.
        var files = content.Items.Where(item => !item.IsFolder).ToList();
        Rows.ItemsSource = (files.Count > 0 ? files : content.Items).Select(item => new Row(item)).ToList();
    }

    private sealed class Row(ZipItem item)
    {
        private readonly int _slash = item.Name.AsSpan().TrimEnd("/\\").LastIndexOfAny('/', '\\');

        public string FullName => item.Name;

        public string Name => item.Name[(_slash + 1)..].TrimEnd('/', '\\');

        public string Folder => _slash > 0 ? "   " + item.Name[.._slash] : "";

        public string Size => item.IsFolder ? "" : DanishText.Size(Math.Max(0, item.Size));

        /// <summary>Asked for when the row comes on screen, so a long list does not ask for them all.</summary>
        public BitmapSource? Icon => WindowsIcon.For(Path.GetExtension(Name).TrimStart('.').ToLowerInvariant(), item.IsFolder);
    }
}
