using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using Stifinder.Preview.Content;
using Stifinder.Preview.Readers;

namespace Stifinder.Preview.Views;

internal sealed partial class FolderView : UserControl
{
    public FolderView(BitmapSource? icon, FolderSummary summary, DateTime now)
    {
        InitializeComponent();
        Icon.Source = icon;
        if (summary is { Files: 0, Folders: 0, IsCut: false })
        {
            Figures.Text = "Mappen er tom";
            More.Visibility = NewestPart.Visibility = Visibility.Collapsed;
            return;
        }

        var least = summary.IsCut ? "Mindst " : "";
        Figures.Text = $"{least}{DanishText.Count(summary.Files, "fil", "filer")}, {DanishText.Size(summary.Size)}";
        var more = new List<string>();
        if (summary.Folders > 0)
        {
            more.Add("i " + DanishText.Count(summary.Folders, "undermappe", "undermapper"));
        }

        if (summary.CloudOnlyFiles > 0)
        {
            more.Add(DanishText.Count(summary.CloudOnlyFiles, "fil", "filer") + " ligger kun i OneDrive");
        }

        More.Text = string.Join(" · ", more);
        More.Visibility = more.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        Newest.ItemsSource = summary.Newest.Select(file => new Fact(file.Name, DanishText.Time(file.Modified, now))).ToList();
        NewestPart.Visibility = summary.Newest.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }
}
