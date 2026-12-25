using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Stifinder.App.Navigation;
using Stifinder.App.Shell;
using Stifinder.App.Text;
using Stifinder.Core.Model;
using Stifinder.Core.Settings;
using static Stifinder.Core.Text.Speech;

namespace Stifinder.App.ViewModels;

internal sealed record LanguageChoice(string Id, string Name)
{
    /// <summary>What a screen reader says about the row.</summary>
    public override string ToString() => Name;
}

internal sealed record ModelChoice(string Id, string Name)
{
    /// <summary>What a screen reader says about the row.</summary>
    public override string ToString() => Name;
}

internal sealed record HotkeyChoice(string Gesture, string Name)
{
    /// <summary>What a screen reader says about the row.</summary>
    public override string ToString() => Name;
}

internal sealed record IndexedFolder(string Path, string Name)
{
    /// <summary>What a screen reader says about the row.</summary>
    public override string ToString() => Name;
}

/// <summary>Every change is saved at once. There is no OK button to forget.</summary>
internal sealed partial class SettingsViewModel : ObservableObject, IDisposable
{
    private readonly AppServices _services;
    private readonly IAppShell _shell;
    private readonly IWindowHost _host;
    private AppSettings _saved;
    private bool _isLoading;

    public SettingsViewModel(AppServices services, IAppShell shell, IWindowHost host)
    {
        _services = services;
        _shell = shell;
        _host = host;
        _saved = services.Settings.Load();
        Models = [.. AiModels.All.Select(model => new ModelChoice(model.Id, model.Name))];
        Hotkeys = [.. HotkeyGesture.Choices.Append(_saved.Hotkey).Distinct().Select(gesture => new HotkeyChoice(gesture, HotkeyGesture.DisplayName(gesture)))];
        DataFolder = services.Paths.Root;
        Load();
        _services.Index.Changed += OnIndexChanged;
    }

    /// <summary>Each language is written in itself, so it can be found by someone who cannot read the other one.</summary>
    public IReadOnlyList<LanguageChoice> Languages { get; } = [new(Danish, "Dansk"), new(English, "English")];

    public IReadOnlyList<ModelChoice> Models { get; }

    public IReadOnlyList<HotkeyChoice> Hotkeys { get; }

    public string DataFolder { get; }

    /// <summary>The same folder without the name of the user in it.</summary>
    public string DataFolderText => DataFolder.Replace(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "%LOCALAPPDATA%", StringComparison.OrdinalIgnoreCase);

    public ObservableCollection<IndexedFolder> IndexedFolders { get; } = [];

    public ObservableCollection<IndexedFolder> ExcludedFolders { get; } = [];

    /// <summary>Then the programs on it are left out, and the page says so.</summary>
    public bool HasWholeDrive => IndexedFolders.Any(folder => System.IO.Path.GetPathRoot(folder.Path) == folder.Path);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNewLanguage), nameof(LanguageMessage), nameof(RestartText))]
    public partial LanguageChoice? Language { get; set; }

    /// <summary>The texts are put in the window when it is made, so another language waits for the next start.</summary>
    public bool HasNewLanguage => Language is { } language && language.Id != Core.Text.Speech.Language;

    public string? LanguageMessage => HasNewLanguage
        ? Say("Stifinder taler dansk, næste gang programmet åbnes.", "Stifinder speaks English the next time it opens.", Language!.Id)
        : null;

    public string RestartText => Say("Åbn igen nu", "Open again now", Language?.Id ?? Danish);

    // Claude

    [ObservableProperty]
    public partial bool HasKey { get; private set; }

    /// <summary>True when a question or a tidy-up can leave the computer.</summary>
    [ObservableProperty]
    public partial bool SendsToClaude { get; private set; }

    [ObservableProperty]
    public partial string NothingSentText { get; private set; } = "";

    [ObservableProperty]
    public partial string? KeyHint { get; private set; }

    [ObservableProperty]
    public partial string? KeyMessage { get; private set; }

    [ObservableProperty]
    public partial bool KeyIsBad { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(TestKeyCommand))]
    public partial bool IsTestingKey { get; private set; }

    [ObservableProperty]
    public partial bool AiEnabled { get; set; }

    [ObservableProperty]
    public partial ModelChoice? Model { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ExcerptText), nameof(SentOnEnterText), nameof(NeverSentText))]
    public partial bool AiMaySeeExcerpts { get; set; }

    public string ExcerptText => AiMaySeeExcerpts
        ? Say("Claude får også korte uddrag af teksten i de filer, der ligner mest.", "Claude also gets short excerpts of the text in the files that fit best.")
        : Say("Teksten inde i filerne bliver på computeren.", "The text inside the files stays on the computer.");

    // What is sent, in plain words. It has to match SmartSearch, AiSorter and Prompts.

    public string SentOnEnterText => Say(
        "Dit spørgsmål, og navn, mappe, type og dato på de filer, der ligner mest.",
        "Your question, and the name, folder, type and date of the files that fit best.")
        + (AiMaySeeExcerpts ? Say(" Også korte uddrag af teksten i dem.", " Also short excerpts of the text in them.") : "");

    public string NeverSentText => (AiMaySeeExcerpts ? Say("Hele filer.", "Whole files.") : Say(
        "Teksten inde i filerne.",
        "The text inside the files.")) + Say(
        " Tal, der ligner CPR-numre, fjernes, før noget sendes.",
        " Numbers that look like Danish CPR numbers are removed before anything is sent.");

    // Index

    [ObservableProperty]
    public partial bool ReadTextInImages { get; set; }

    [ObservableProperty]
    public partial string IndexText { get; private set; } = "";

    [ObservableProperty]
    public partial double IndexShare { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RebuildCommand))]
    public partial bool IsIndexRunning { get; private set; }

    // Shortcut and start

    [ObservableProperty]
    public partial HotkeyChoice? Hotkey { get; set; }

    [ObservableProperty]
    public partial string? HotkeyMessage { get; private set; }

    [ObservableProperty]
    public partial bool StartWithWindows { get; set; }

    [ObservableProperty]
    public partial bool KeepInTray { get; set; }

    // Windows' right-click menu

    [ObservableProperty]
    public partial bool ShellMenuInstalled { get; set; }

    [ObservableProperty]
    public partial bool ClassicMenu { get; set; }

    [ObservableProperty]
    public partial bool ClassicMenuChanged { get; private set; }

    /// <summary>Completes when the index has looked at the folders after the latest change.</summary>
    public Task Idle { get; private set; } = Task.CompletedTask;

    /// <summary>Reads everything again, for when the page opens.</summary>
    public void Load()
    {
        _isLoading = true;
        _saved = _services.Settings.Load();
        LoadKey();
        Language = Languages.FirstOrDefault(language => language.Id == _saved.Language) ?? Languages[0];
        AiEnabled = _saved.AiEnabled;
        Model = Models.FirstOrDefault(model => model.Id == _saved.AiModel) ?? Models[0];
        AiMaySeeExcerpts = _saved.AiMaySeeExcerpts;
        ReadTextInImages = _saved.ReadTextInImages;
        Hotkey = Hotkeys.FirstOrDefault(choice => choice.Gesture == _saved.Hotkey) ?? Hotkeys[0];
        HotkeyMessage = _shell.ActiveHotkey is null ? Say("Et andet program bruger genvejen. Vælg en anden.", "Another program uses the shortcut. Choose another one.") : null;
        StartWithWindows = Ask(() => _services.Autostart.IsEnabled, _saved.StartWithWindows);
        KeepInTray = _saved.KeepInTray;
        ShellMenuInstalled = Ask(() => _services.ShellMenu.IsInstalled, false);
        ClassicMenu = Ask(() => _services.ShellMenu.ClassicMenuEnabled, false);
        UpdateClaude();
        ShowFolders();
        UpdateIndex();
        _isLoading = false;
    }

    /// <summary>Takes the key straight from the password box, so it is never kept in a property.</summary>
    public void SaveKey(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            ShowKeyMessage(Say("Sæt nøglen ind først.", "Put the key in first."), isBad: true);
            return;
        }

        try
        {
            _services.Keys.Save(key.Trim());
            LoadKey();
            ShowKeyMessage(Say("Nøglen er gemt. Kun din egen bruger på computeren kan læse den.", "The key is saved. Only your own user on the computer can read it."), isBad: false);
        }
        catch (FormatException e)
        {
            // The key store explains what a key looks like, and never repeats what was typed.
            ShowKeyMessage(e.Message, isBad: true);
        }
        catch (Exception e)
        {
            Log.ErrorKind("Gem nøgle", e);
            ShowKeyMessage(Say("Nøglen kunne ikke gemmes. Prøv igen om lidt.", "The key could not be saved. Try again in a moment."), isBad: true);
        }
    }

    public Task AddFolderAsync(string path) => ChangeFoldersAsync(settings => settings with
    {
        IndexedFolders = SettingsStore.WithoutNested(settings.IndexedFolders.Append(path)),
        ExcludedFolders = [.. settings.ExcludedFolders.Where(folder => !PathText.SamePath(folder, path))],
    });

    public Task ExcludeFolderAsync(string path) => ChangeFoldersAsync(settings => settings with
    {
        ExcludedFolders = SettingsStore.WithoutNested(settings.ExcludedFolders.Append(path)),
    });

    public void Dispose() => _services.Index.Changed -= OnIndexChanged;

    partial void OnAiEnabledChanged(bool value)
    {
        Save(settings => settings with { AiEnabled = value });
        UpdateClaude();
    }

    partial void OnLanguageChanged(LanguageChoice? value) => Save(settings => value is null ? settings : settings with { Language = value.Id });

    [RelayCommand]
    private void Restart() => _shell.Restart();

    partial void OnModelChanged(ModelChoice? value) => Save(settings => value is null ? settings : settings with { AiModel = value.Id });

    partial void OnAiMaySeeExcerptsChanged(bool value) => Save(settings => settings with { AiMaySeeExcerpts = value });

    partial void OnReadTextInImagesChanged(bool value)
    {
        if (!_isLoading)
        {
            // The index only looks at the setting when it goes through the folders.
            Save(settings => settings with { ReadTextInImages = value });
            Idle = RescanAsync();
        }
    }

    partial void OnKeepInTrayChanged(bool value) => Save(settings => settings with { KeepInTray = value });

    partial void OnHotkeyChanged(HotkeyChoice? oldValue, HotkeyChoice? newValue)
    {
        if (_isLoading || newValue is null)
        {
            return;
        }

        if (_shell.TryUseHotkey(newValue.Gesture))
        {
            HotkeyMessage = null;
            Save(settings => settings with { Hotkey = newValue.Gesture });
            return;
        }

        HotkeyMessage = Say($"{newValue.Name} bruges af et andet program. ", $"{newValue.Name} is used by another program. ") + (_shell.ActiveHotkey is { } active
            ? Say($"{HotkeyGesture.DisplayName(active)} virker stadig.", $"{HotkeyGesture.DisplayName(active)} still works.")
            : Say("Vælg en anden.", "Choose another one."));
    }

    partial void OnStartWithWindowsChanged(bool value)
    {
        if (Change(Say("Start med Windows", "Starting with Windows"), () => _services.Autostart.SetEnabled(value, _shell.ApplicationPath)))
        {
            Save(settings => settings with { StartWithWindows = value });
        }
    }

    partial void OnShellMenuInstalledChanged(bool value) => Change(Say("Højreklikmenuen", "The right-click menu"), () =>
    {
        if (value)
        {
            _services.ShellMenu.Install(_shell.ApplicationPath);
        }
        else
        {
            _services.ShellMenu.Remove();
        }
    });

    partial void OnClassicMenuChanged(bool value)
    {
        if (Change(Say("Den klassiske menu", "The classic menu"), () => _services.ShellMenu.ClassicMenuEnabled = value))
        {
            ClassicMenuChanged = true;
        }
    }

    private bool CanTestKey => !IsTestingKey;

    [RelayCommand(CanExecute = nameof(CanTestKey))]
    private async Task TestKeyAsync()
    {
        IsTestingKey = true;
        KeyMessage = Say("Spørger Claude", "Asking Claude");
        KeyIsBad = false;
        try
        {
            await Task.Run(() => _services.Assistant.TestAsync());
            ShowKeyMessage(Say("Nøglen virker.", "The key works."), isBad: false);
        }
        catch (AssistantException e)
        {
            ShowKeyMessage(e.Message, isBad: true);
        }
        catch (Exception e)
        {
            Log.ErrorKind("Prøv nøgle", e);
            ShowKeyMessage(Say("Claude svarede ikke. Se, om der er internet, og prøv igen.", "Claude did not answer. Check the internet and try again."), isBad: true);
        }
        finally
        {
            IsTestingKey = false;
        }
    }

    [RelayCommand]
    private void RemoveKey()
    {
        if (Change(Say("Nøglen", "The key"), _services.Keys.Remove))
        {
            LoadKey();
            ShowKeyMessage(Say("Nøglen er slettet fra computeren.", "The key is deleted from the computer."), isBad: false);
        }
    }

    [RelayCommand]
    private Task RemoveFolderAsync(IndexedFolder folder)
    {
        if (IndexedFolders.Count == 1)
        {
            // An empty list means the usual folders, so taking away the last one would bring them all back.
            _host.Tell(Say("Der skal være mindst én mappe at søge i. Tilføj en anden først.", "There has to be at least one folder to search in. Add another one first."));
            return Task.CompletedTask;
        }

        return ChangeFoldersAsync(settings => settings with
        {
            IndexedFolders = [.. settings.IndexedFolders.Where(path => !PathText.SamePath(path, folder.Path))],
        });
    }

    [RelayCommand]
    private Task IncludeFolderAsync(IndexedFolder folder) => ChangeFoldersAsync(settings => settings with
    {
        ExcludedFolders = [.. settings.ExcludedFolders.Where(path => !PathText.SamePath(path, folder.Path))],
    });

    private bool CanRebuild => !IsIndexRunning;

    [RelayCommand(CanExecute = nameof(CanRebuild))]
    private async Task RebuildAsync()
    {
        try
        {
            IsIndexRunning = true;
            await Task.Run(() => _services.Index.RebuildAsync());
        }
        catch (Exception e)
        {
            Log.Error("Læs alt igen", e);
            _host.Tell(Say("Filerne kunne ikke læses igen. De er ikke rørt. Prøv igen om lidt.", "The files could not be read again. They have not been touched. Try again in a moment."));
        }
        finally
        {
            UpdateIndex();
        }
    }

    [RelayCommand]
    private void OpenDataFolder() => _host.Go(Navigation.Location.Folder(DataFolder));

    private Task ChangeFoldersAsync(Func<AppSettings, AppSettings> change)
    {
        Save(change);
        ShowFolders();
        return Idle = RescanAsync();
    }

    private async Task RescanAsync()
    {
        try
        {
            await Task.Run(() => _services.Index.RescanAsync());
        }
        catch (Exception e)
        {
            Log.Error("Mapper i søgningen", e);
        }
    }

    private void Save(Func<AppSettings, AppSettings> change)
    {
        if (_isLoading)
        {
            return;
        }

        try
        {
            // Read again first: another part of the program may have saved in the meantime.
            _saved = change(_services.Settings.Load());
            _services.Settings.Save(_saved);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Error("Gem indstillinger", e);
            _host.Tell(Say("Indstillingen kunne ikke gemmes. Prøv igen om lidt.", "The setting could not be saved. Try again in a moment."));
        }
    }

    private bool Change(string what, Action action)
    {
        if (_isLoading)
        {
            return false;
        }

        try
        {
            action();
            return true;
        }
        catch (Exception e)
        {
            Log.Error(what, e);
            _host.Tell(Say($"{what} kunne ikke ændres. Prøv igen om lidt.", $"{what} could not be changed. Try again in a moment."));
            Load();
            return false;
        }
    }

    private void ShowFolders()
    {
        IndexedFolders.Clear();
        ExcludedFolders.Clear();
        foreach (var path in _saved.IndexedFolders)
        {
            IndexedFolders.Add(new(path, _host.FriendlyPath(path)));
        }

        foreach (var path in _saved.ExcludedFolders)
        {
            ExcludedFolders.Add(new(path, _host.FriendlyPath(path)));
        }

        OnPropertyChanged(nameof(HasWholeDrive));
    }

    private void LoadKey()
    {
        HasKey = Ask(() => _services.Keys.HasKey, false);
        KeyHint = HasKey ? $"•••• {Ask(() => _services.Keys.Hint, null)}" : null;
        KeyMessage = null;
        KeyIsBad = false;
        UpdateClaude();
    }

    private void UpdateClaude()
    {
        SendsToClaude = AiEnabled && HasKey;
        NothingSentText = AiEnabled ? Say("Der er ingen nøgle, så der sendes ingenting.", "There is no key, so nothing is sent.") : Say("Claude er slået fra, så der sendes ingenting.", "Claude is switched off, so nothing is sent.");
    }

    private void ShowKeyMessage(string message, bool isBad)
    {
        KeyMessage = message;
        KeyIsBad = isBad;
    }

    private void OnIndexChanged(object? sender, EventArgs e) => _host.OnUiThread(UpdateIndex);

    private void UpdateIndex()
    {
        var progress = _services.Index.Progress;
        IsIndexRunning = progress.IsRunning;
        IndexShare = progress is { IsRunning: true, ContentTotal: > 0 } ? (double)progress.ContentDone / progress.ContentTotal : 0;
        IndexText = Describe(progress);
    }

    internal static string Describe(IndexProgress progress)
    {
        if (HomeViewModel.Describe(progress) is { } running)
        {
            return running;
        }

        if (progress.LastFullScanUtc is not { } scanned)
        {
            return Say("Mapperne er ikke gennemgået endnu.", "The folders have not been looked through yet.");
        }

        var found = progress.FilesSeen == 0
            ? Say("Der er ingen filer i mapperne.", "There are no files in the folders.")
            : Say(
                $"{OnScreen.Count(progress.FilesSeen, "fil eller mappe", "filer og mapper")} er klar til søgning.",
                $"{OnScreen.Count(progress.FilesSeen, "file or folder is", "files and folders are")} ready to be searched.");
        return Say($"{found} Senest gennemgået: {Lower(OnScreen.When(scanned))}.", $"{found} Last looked through: {Lower(OnScreen.When(scanned))}.");
    }

    private static string Lower(string text) => char.ToLowerInvariant(text[0]) + text[1..];

    private static T Ask<T>(Func<T> question, T otherwise)
    {
        try
        {
            return question();
        }
        catch (Exception e)
        {
            Log.Error("Indstillinger", e);
            return otherwise;
        }
    }
}
