using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Stifinder.App.Files;
using Stifinder.App.Shell;
using Stifinder.App.Text;
using Stifinder.Core.Model;
using static Stifinder.Core.Text.Speech;

namespace Stifinder.App.ViewModels;

/// <summary>The file or folder the preview is about.</summary>
internal sealed record PreviewSubject(string Path, string Name, bool IsFolder, string FolderText, string TypeText, string SizeText, string DateText)
{
    public PreviewSubject(FolderItem item, string folderText)
        : this(item.Path, item.Name, item.IsFolder, folderText, item.TypeText, item.IsFolder ? "" : OnScreen.Size(item.Size), OnScreen.When(item.ModifiedUtc))
    {
    }

    public PreviewSubject(FileEntry entry, string folderText)
        : this(new FolderItem(entry.Path, entry.Name, entry.IsFolder, entry.Size, entry.ModifiedUtc), folderText)
    {
    }

    public string TypeAndSize => SizeText.Length == 0 ? TypeText : $"{TypeText}  ·  {SizeText}";
}

/// <summary>What is chosen, seen beside the list in a panel, or large on top of the window after a press on space.</summary>
internal sealed partial class PreviewViewModel : ObservableObject
{
    private readonly ItemActions _actions;
    private readonly IWindowHost _host;
    private readonly UiStateStore _state;
    private bool _isPicked;

    public PreviewViewModel(ItemActions actions, IWindowHost host, UiStateStore state)
    {
        _actions = actions;
        _host = host;
        _state = state;
        IsPanelOpen = !state.Current.PreviewClosed;
    }

    /// <summary>Raised when the preview must stop using the file at once, before the event returns.</summary>
    public event EventHandler? ReleaseRequested;

    [ObservableProperty]
    public partial PreviewSubject? Subject { get; private set; }

    /// <summary>What is said when there is no single file to show.</summary>
    [ObservableProperty]
    public partial string? Message { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsPanel))]
    public partial bool IsPanelOpen { get; set; }

    /// <summary>Set by the window: a narrow one has no room for a panel, but still for a quick look.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsPanel), nameof(CanShowPanel))]
    public partial bool HasRoom { get; set; }

    /// <summary>True on the pages with files to choose from.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsPanel), nameof(CanShowPanel))]
    public partial bool HasFiles { get; private set; }

    [ObservableProperty]
    public partial bool IsQuickOpen { get; private set; }

    public bool CanShowPanel => HasRoom && HasFiles;

    public bool ShowsPanel => IsPanelOpen && CanShowPanel;

    /// <param name="isPicked">True when the user has chosen it, and not just the program.</param>
    public void Show(PreviewSubject? subject, string? message, bool isPicked)
    {
        HasFiles = true;
        _isPicked = isPicked && subject is not null;
        Subject = subject;
        Message = subject is null ? message : null;
        if (!_isPicked)
        {
            CloseQuick();
        }
    }

    /// <summary>For the pages where nothing can be chosen.</summary>
    public void Leave()
    {
        HasFiles = false;
        _isPicked = false;
        CloseQuick();
        Subject = null;
        Message = null;
    }

    public void ToggleQuick() => IsQuickOpen = !IsQuickOpen && _isPicked;

    [RelayCommand]
    public void CloseQuick() => IsQuickOpen = false;

    public void Release() => ReleaseRequested?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private void TogglePanel()
    {
        if (CanShowPanel)
        {
            IsPanelOpen = !IsPanelOpen;
        }
    }

    [RelayCommand]
    private void Open(string path) => _host.Open(path);

    /// <summary>A link in a file can go anywhere, so the message names the place, and nothing opens without a click on it.</summary>
    public void AskAboutLink(Uri address) =>
        _host.Tell(Say($"Linket i filen går til {address.IdnHost}", $"The link in the file goes to {address.IdnHost}"), Say("Åbn i browseren", "Open in the browser"), () => _ = _actions.OpenLinkAsync(address));

    partial void OnIsPanelOpenChanged(bool value) => _state.Change(state => state with { PreviewClosed = !value });
}
