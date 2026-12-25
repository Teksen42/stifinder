using System.ComponentModel;
using System.Windows.Controls;
using Stifinder.App.Demo;
using Stifinder.App.ViewModels;
using Stifinder.Preview;

namespace Stifinder.App.Views;

/// <summary>The place for a preview, in the panel beside the list and in the quick look on top of the window.</summary>
internal sealed partial class PreviewSlot : UserControl
{
    private PreviewViewModel? _preview;
    private PreviewSubject? _shown;

    public PreviewSlot()
    {
        InitializeComponent();
        Place.Children.Remove(DemoPreview.Index is null ? DemoPane : Pane);
        DataContextChanged += (_, e) => Follow(e.NewValue as PreviewViewModel);
    }

    private void Follow(PreviewViewModel? preview)
    {
        if (_preview is not null)
        {
            _preview.PropertyChanged -= OnPreviewChanged;
            _preview.ReleaseRequested -= OnReleaseRequested;
        }

        _preview = preview;
        if (_preview is not null)
        {
            _preview.PropertyChanged += OnPreviewChanged;
            _preview.ReleaseRequested += OnReleaseRequested;
        }
    }

    private void OnReleaseRequested(object? sender, EventArgs e) => Pane.Release();

    private void OnLink(object sender, LinkRequestedEventArgs e)
    {
        // The address comes from inside a file, so the user is asked where it goes before the browser opens.
        e.Handled = true;
        _preview?.AskAboutLink(e.Address);
    }

    private void OnPreviewChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(PreviewViewModel.Subject))
        {
            return;
        }

        // The same file with another size or time has been written to. The pane only sees the path, so it must be told.
        if (_preview!.Subject is { } subject && _shown?.Path == subject.Path)
        {
            Pane.Refresh();
            DemoPane.Refresh();
        }

        _shown = _preview.Subject;
    }
}
