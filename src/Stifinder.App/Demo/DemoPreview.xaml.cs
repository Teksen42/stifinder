using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Stifinder.App.Theme;
using Stifinder.Core.Model;

namespace Stifinder.App.Demo;

/// <summary>
/// The preview of the made-up files. They are not on the disk, so <see cref="Preview.PreviewPane"/> has nothing to read:
/// this shows the icon, the facts from the list, and the text the demo has given the file. It is used in the same way.
/// </summary>
internal sealed partial class DemoPreview : UserControl
{
    public static readonly DependencyProperty PathProperty = DependencyProperty.Register(
        nameof(Path), typeof(string), typeof(DemoPreview), new PropertyMetadata(null, (d, _) => ((DemoPreview)d).Restart()));

    public static readonly DependencyProperty OpenCommandProperty = DependencyProperty.Register(nameof(OpenCommand), typeof(ICommand), typeof(DemoPreview));

    private const int MostLetters = 6000;
    private int _reading;

    public DemoPreview()
    {
        InitializeComponent();
        IsVisibleChanged += (_, _) => Restart();
    }

    /// <summary>Set once when the demo starts. Null in the real program, which then uses the real preview.</summary>
    public static IFileIndex? Index { get; set; }

    public string? Path
    {
        get => (string?)GetValue(PathProperty);
        set => SetValue(PathProperty, value);
    }

    public ICommand? OpenCommand
    {
        get => (ICommand?)GetValue(OpenCommandProperty);
        set => SetValue(OpenCommandProperty, value);
    }

    /// <summary>Reads again, for when the file has changed.</summary>
    public void Refresh() => Restart();

    private async void Restart()
    {
        var reading = ++_reading;
        if (!IsVisible || Path is not { Length: > 0 } path || Index is not { } index)
        {
            return;
        }

        string? text = null;
        try
        {
            // The arrow keys can run through many files. Only the one they stop at is worth reading.
            await Task.Delay(60);
            if (reading != _reading)
            {
                return;
            }

            text = await Task.Run(() => index.Find(path) is { IsFolder: false } entry ? index.GetText(entry.Id) : null);
        }
        catch (Exception e)
        {
            Log.Error("Visning", e);
        }

        if (reading == _reading)
        {
            Show(path, text);
        }
    }

    private void Show(string path, string? text)
    {
        var hasText = !string.IsNullOrWhiteSpace(text);
        var wasText = Page.Visibility == Visibility.Visible;
        Words.Text = hasText ? text![..Math.Min(text!.Length, MostLetters)].Trim() : "";
        Words.FontFamily = (FontFamily)FindResource(FileKinds.FromExtension(System.IO.Path.GetExtension(path)) == FileKind.Code ? "MonoFont" : "TextFont");
        Page.Visibility = hasText ? Visibility.Visible : Visibility.Collapsed;
        Icon.Visibility = hasText ? Visibility.Collapsed : Visibility.Visible;
        if (hasText != wasText)
        {
            Motion.Enter(hasText ? Page : Icon, rise: 0, milliseconds: 160);
        }
    }

    private void OnOpen(object sender, RoutedEventArgs e)
    {
        if (OpenCommand?.CanExecute(Path) == true)
        {
            OpenCommand.Execute(Path);
        }
    }
}
