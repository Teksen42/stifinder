using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Stifinder.App.ViewModels;

/// <summary>A message at the bottom of the window that goes away by itself.</summary>
internal sealed partial class ToastViewModel : ObservableObject, IDisposable
{
    private CancellationTokenSource _hiding = new();
    private Action? _action;

    [ObservableProperty]
    public partial string? Message { get; private set; }

    [ObservableProperty]
    public partial string? ActionText { get; private set; }

    [ObservableProperty]
    public partial bool IsShown { get; private set; }

    public async void Show(string message, string? actionText, Action? action)
    {
        await _hiding.CancelAsync();
        _hiding = new CancellationTokenSource();
        var token = _hiding.Token;
        Message = message;
        ActionText = actionText;
        _action = action;
        IsShown = true;
        try
        {
            // Long enough to be read, and longer when there is something to press.
            await Task.Delay(TimeSpan.FromMilliseconds(2500 + (message.Length * 45) + (action is null ? 0 : 4000)), token);
            IsShown = false;
        }
        catch (OperationCanceledException)
        {
            // Closed by the user or replaced by a newer message.
        }
    }

    public void Dispose()
    {
        _hiding.Cancel();
        _hiding.Dispose();
    }

    [RelayCommand]
    private void Close()
    {
        _hiding.Cancel();
        IsShown = false;
    }

    [RelayCommand]
    private void Act()
    {
        Close();
        _action?.Invoke();
    }
}
