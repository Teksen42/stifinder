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

    /// <summary>Goes up with every message, so a screen reader also says one that is the same as the last.</summary>
    [ObservableProperty]
    public partial int Told { get; private set; }

    /// <summary>
    /// How long a message stays: enough to read it slowly, and longer when there is something to press, because the
    /// button also has to be reached with the keyboard.
    /// </summary>
    internal static TimeSpan TimeFor(string message, bool hasAction) =>
        TimeSpan.FromMilliseconds(3000 + (message.Length * 65) + (hasAction ? 8000 : 0));

    public async void Show(string message, string? actionText, Action? action)
    {
        await _hiding.CancelAsync();
        _hiding = new CancellationTokenSource();
        var token = _hiding.Token;
        Message = message;
        ActionText = actionText;
        _action = action;
        IsShown = true;
        Told++;
        try
        {
            await Task.Delay(TimeFor(message, action is not null), token);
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
