using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using Stifinder.Preview.Content;
using Stifinder.Preview.Readers;
using static Stifinder.Core.Text.Speech;

namespace Stifinder.Preview.Views;

internal sealed partial class FolderView : UserControl
{
    public FolderView(BitmapSource? icon, FolderSummary summary, DateTime now)
    {
        InitializeComponent();
        Icon.Source = icon;
        if (summary is { Files: 0, Folders: 0, IsCut: false })
        {
            Figures.Text = Say("Mappen er tom", "The folder is empty");
            More.Visibility = NewestPart.Visibility = Visibility.Collapsed;
            return;
        }

        var least = summary.IsCut ? Say("Mindst ", "At least ") : "";
        Figures.Text = $"{least}{OnScreen.Files(summary.Files)}, {OnScreen.Size(summary.Size)}";
        var more = new List<string>();
        if (summary.Folders > 0)
        {
            more.Add(OnScreen.Count(summary.Folders, Say("undermappe", "subfolder"), Say("undermapper", "subfolders")));
        }

        if (summary.CloudOnlyFiles > 0)
        {
            more.Add(OnScreen.Files(summary.CloudOnlyFiles) + Say(" ligger kun i OneDrive", " only in OneDrive"));
        }

        More.Text = string.Join(" · ", more);
        More.Visibility = more.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        Newest.ItemsSource = summary.Newest.Select(file => new Fact(file.Name, OnScreen.Time(file.Modified, now))).ToList();
        NewestPart.Visibility = summary.Newest.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }
}
