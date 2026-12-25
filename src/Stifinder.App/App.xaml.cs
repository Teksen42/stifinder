using System.Windows;
using System.Windows.Threading;
using Stifinder.App.Controls;
using Stifinder.App.Demo;
using Stifinder.App.Shell;
using Stifinder.App.Theme;
using Stifinder.App.ViewModels;
using Stifinder.App.Views;
using Stifinder.Core.Model;
using Stifinder.Core.Settings;
using Stifinder.Core.Windows;
using static Stifinder.Core.Text.Speech;

namespace Stifinder.App;

/// <summary>The program around the window: tray icon, hotkey, second starts, and what happens when something goes wrong.</summary>
internal sealed partial class App : Application, IAppShell, IDisposable
{
    private readonly StartArguments _arguments;
    private readonly SingleInstance _instance;
    private AppParts? _parts;
    private MainViewModel? _main;
    private MainWindow? _window;
    private MessageWindow? _messages;
    private GlobalHotkey? _hotkey;
    private TrayIcon? _tray;
    private int _errorsInARow;
    private string _demoHotkey = new AppSettings().Hotkey;

    /// <summary>
    /// WPF keeps Alt+Left and Alt+Right in every list for the width of table columns, also in a list without columns. Here they
    /// are back and forward. The switch is read once, when the first list is made.
    /// </summary>
    static App() => AppContext.SetSwitch("System.Windows.Controls.OptOutOfGridColumnResizeUsingKeyboard", true);

    public App(StartArguments arguments, SingleInstance instance)
    {
        _arguments = arguments;
        _instance = instance;
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        DispatcherUnhandledException += OnError;
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Error("Uventet fejl", e.ExceptionObject as Exception ?? new InvalidOperationException("Ukendt"));
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Log.Error("Fejl i baggrunden", e.Exception);
            e.SetObserved();
        };
        InitializeComponent();
    }

    public string? ActiveHotkey => HasTray ? _hotkey?.Active : _demoHotkey;

    public string ApplicationPath => Environment.ProcessPath!;

    /// <summary>True when the program should be started again as soon as this one has let go of everything.</summary>
    public bool OpensAgain { get; private set; }

    /// <summary>The demo leaves the hotkey and the tray to the real program.</summary>
#if DEBUG
    private bool HasTray => !_arguments.Demo || Debugging.Outside.Requested is not null;
#else
    private bool HasTray => !_arguments.Demo;
#endif

    internal MainWindow? Shown => _window;

    internal MainViewModel? MainModel => _main;

    internal AppParts? Parts => _parts;

    public bool TryUseHotkey(string gesture)
    {
        if (!HasTray)
        {
            _demoHotkey = gesture;
            return true;
        }

        return _hotkey?.TryUse(gesture) == true;
    }

    public void Restart()
    {
        if (_main?.Tidy.IsWorking == true)
        {
            _main.Tell(Say("Vent, til oprydningen er færdig.", "Wait until the tidy-up is finished."));
            return;
        }

        OpensAgain = true;
        Quit();
    }

    public void Dispose()
    {
        _tray?.Dispose();
        _hotkey?.Dispose();
        _messages?.Dispose();
        _main?.Dispose();
        (_parts?.Icons as IDisposable)?.Dispose();
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ThemeManager.Start();
        _parts = CreateParts();
        FileIcon.Icons = _parts.Icons;
        DemoPreview.Index = _arguments.Demo ? _parts.Services.Index : null;
        _messages = new MessageWindow();
        _hotkey = new GlobalHotkey(_messages);
        _hotkey.Pressed += (_, _) => _window?.BringToFront(focusSearch: true);
        if (HasTray)
        {
            _hotkey.TryUse(_parts.Services.Settings.Load().Hotkey);
            _tray = new TrayIcon(_messages, "Stifinder");
            _tray.Opened += (_, _) => _window?.BringToFront(focusSearch: false);
            _tray.ExitChosen += (_, _) => Quit();
        }

        _main = new MainViewModel(_parts, this, action => Dispatcher.InvokeAsync(action));
        _window = new MainWindow(_main, _parts.State);
        _window.HideRequested += (_, _) => OnWindowClosed();
        _instance.Received += (_, arguments) => Dispatcher.InvokeAsync(() => OnSecondStart(StartArgumentsParser.Parse([.. arguments])));
        _instance.Listen();
        SessionEnding += (_, _) => Quit();
#if DEBUG
        Debugging.Pictures.Requested?.Prepare(_window);
        Debugging.Outside.Requested?.Prepare(this, _window);
#endif
        if (_arguments.Mode != StartMode.Background)
        {
            _window.Show();
            if (ActiveHotkey is null)
            {
                _main.Tell(Say(
                    $"Genvejen {HotkeyGesture.DisplayName(_parts.Services.Settings.Load().Hotkey)} bruges af et andet program.",
                    $"The shortcut {HotkeyGesture.DisplayName(_parts.Services.Settings.Load().Hotkey)} is used by another program."), Say(
                    "Vælg en anden",
                    "Choose another"), () => _main.Go(Navigation.Location.Settings));
            }
        }

        await _main.StartAsync(_arguments);
#if DEBUG
        if (Debugging.Pictures.Requested is { } pictures)
        {
            await pictures.TakeAsync(this);
            return;
        }
#endif
        await _main.StartIndexAsync();
        await RefreshMenuAsync(_parts.Services.ShellMenu);
    }

    private AppParts CreateParts()
    {
#if DEBUG
        if (Debugging.Outside.Requested?.MakeParts(message => _main?.Tell(message)) is { } parts)
        {
            return parts;
        }
#endif
        return _arguments.Demo ? Composition.CreateDemo(message => _main?.Tell(message)) : Composition.CreateReal();
    }

    /// <summary>An editor may have been installed, moved or removed since last time. Does nothing when the menu is not installed.</summary>
    private static async Task RefreshMenuAsync(IShellMenu menu)
    {
        try
        {
            await Task.Run(() => (menu as ShellMenu)?.Refresh());
        }
        catch (Exception e)
        {
            Log.Error("Højreklikmenuen", e);
        }
    }

    private void OnSecondStart(StartArguments arguments)
    {
        if (arguments.Mode == StartMode.Background)
        {
            return;
        }

        _window!.BringToFront(focusSearch: arguments.Path is null);
        _main!.Start(arguments);
    }

    private void OnWindowClosed()
    {
        if (!HasTray || !_parts!.Services.Settings.Load().KeepInTray)
        {
            Quit();
            return;
        }

        _window!.Hide();
    }

    internal async void Quit()
    {
        if (_window is not null)
        {
            _window.IsClosingForGood = true;
            _window.Close();
        }

        // The icon goes first, so it does not stay behind while the index is closed.
        _tray?.Dispose();
        _tray = null;
        if (_parts is not null)
        {
            try
            {
                await _parts.Services.Index.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
            }
            catch (Exception e)
            {
                Log.Error("Lukning af indekset", e);
            }

            (_parts.Services.Tidy as IDisposable)?.Dispose();
            (_parts.Services.Assistant as IDisposable)?.Dispose();
        }

        Shutdown();
    }

    private void OnError(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error("Vindue", e.Exception);
#if DEBUG
        if (Debugging.Pictures.Requested is { } pictures)
        {
            pictures.Fail(e.Exception);
            Environment.Exit(3); // the pictures are taken while the user works, so nothing may appear on his screen
        }
#endif
        if (_window is not { IsLoaded: true } || ++_errorsInARow > 8)
        {
            // Nothing to show the message in, or an error that keeps coming back.
            e.Handled = true;
            NativeMessage.Show(Say(
                "Stifinder er nødt til at lukke. Åbn programmet igen.\n\nBliver det ved, står årsagen i denne fil:\n",
                "Stifinder has to close. Open the program again.\n\nIf it goes on, the reason is in this file:\n") + (_parts?.Services.Paths.LogFile ?? "%LOCALAPPDATA%\\Stifinder\\log.txt"));
            Environment.Exit(1);
        }

        e.Handled = true;
        _main?.Tell(Say(
            "Noget gik galt i Stifinder. Prøv igen. Bliver det ved, så luk programmet, og åbn det igen.",
            "Something went wrong in Stifinder. Try again. If it goes on, close the program and open it again."));
        Dispatcher.InvokeAsync(
            async () =>
            {
                await Task.Delay(5000);
                _errorsInARow = 0;
            },
            DispatcherPriority.Background);
    }
}
