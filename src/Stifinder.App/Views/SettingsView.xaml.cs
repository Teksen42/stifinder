using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using Stifinder.App.ViewModels;
using static Stifinder.Core.Text.Speech;

namespace Stifinder.App.Views;

internal sealed partial class SettingsView : UserControl
{
    public SettingsView() => InitializeComponent();

    private SettingsViewModel Settings => (SettingsViewModel)DataContext;

#if DEBUG
    internal void ScrollForPicture(int pages) => Scroller.ScrollToVerticalOffset(Scroller.ViewportHeight * pages);
#endif

    /// <summary>The key goes straight from the box to the encrypted file, and the box is emptied.</summary>
    private void OnSaveKey(object sender, RoutedEventArgs e)
    {
        Settings.SaveKey(KeyBox.Password);
        KeyBox.Clear();
    }

    private void OnKeyBoxKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            OnSaveKey(sender, e);
        }
    }

    private async void OnAddFolder(object sender, RoutedEventArgs e)
    {
        if (Ask(Say("Vælg en mappe, der skal kunne søges i", "Choose a folder to search in")) is { } folder)
        {
            await Settings.AddFolderAsync(folder);
        }
    }

    private async void OnExcludeFolder(object sender, RoutedEventArgs e)
    {
        if (Ask(Say("Vælg en mappe, der skal holdes ude", "Choose a folder to leave out")) is { } folder)
        {
            await Settings.ExcludeFolderAsync(folder);
        }
    }

    private string? Ask(string title)
    {
        var dialog = new OpenFolderDialog { Title = title };
        return dialog.ShowDialog(Window.GetWindow(this)) == true ? dialog.FolderName : null;
    }
}
