using System.ComponentModel;
using System.Windows.Controls;
using Stifinder.App.ViewModels;

namespace Stifinder.App.Views;

/// <summary>The place for a preview, in the panel beside the list and in the quick look on top of the window.</summary>
internal sealed partial class PreviewSlot : UserControl
{
    private PreviewViewModel? _preview;
    private PreviewSubject? _shown;

    public PreviewSlot()
    {
        InitializeComponent();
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
        }

        _shown = _preview.Subject;
    }
}
