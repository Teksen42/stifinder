using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Stifinder.App.Theme;

/// <summary>
/// Windows lets the cursor in a text field stand still when nothing has been typed for five seconds, because every blink
/// keeps the computer awake. WPF blinks for as long as the field has the keyboard, and on the front page the search field
/// always has it. WPF starts the blinking again by itself when the cursor moves.
/// </summary>
internal sealed partial class CaretRest
{
    private const uint GetCaretTimeout = 0x2022;

    private readonly DispatcherTimer _patience;

    private CaretRest(TimeSpan patience)
    {
        _patience = new DispatcherTimer(DispatcherPriority.Background) { Interval = patience };
        _patience.Tick += (_, _) => Stop();
    }

    /// <param name="root">The window. Every text field in it is looked after.</param>
    /// <param name="patience">How long the cursor blinks. Without it, what the user has chosen in Windows.</param>
    public static void Watch(UIElement root, TimeSpan? patience = null)
    {
        if ((patience ?? ChosenInWindows()) is not { } time)
        {
            return;
        }

        var rest = new CaretRest(time);
        root.AddHandler(Keyboard.GotKeyboardFocusEvent, new KeyboardFocusChangedEventHandler((_, _) => rest.StartOver()), handledEventsToo: true);
        root.AddHandler(Keyboard.LostKeyboardFocusEvent, new KeyboardFocusChangedEventHandler((_, _) => rest._patience.Stop()), handledEventsToo: true);
        root.AddHandler(Keyboard.KeyUpEvent, new KeyEventHandler((_, _) => rest.StartOver()), handledEventsToo: true);
        root.AddHandler(TextBoxBase.SelectionChangedEvent, new RoutedEventHandler((_, _) => rest.StartOver()), handledEventsToo: true);
    }

    /// <summary>
    /// The clock behind the blinking in a text field, or null when it has none. WPF keeps it to itself, so it is found by its
    /// name. If a later WPF calls it something else, the cursor goes on blinking and nothing else happens.
    /// </summary>
    internal static AnimationClock? BlinkingIn(DependencyObject field)
    {
        if (field.GetType() is { Name: "CaretElement" } caret)
        {
            return caret.GetField("_blinkAnimationClock", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(field) as AnimationClock;
        }

        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(field); i++)
        {
            if (BlinkingIn(VisualTreeHelper.GetChild(field, i)) is { } clock)
            {
                return clock;
            }
        }

        return null;
    }

    private void StartOver()
    {
        _patience.Stop();
        if (Keyboard.FocusedElement is TextBoxBase or System.Windows.Controls.PasswordBox)
        {
            _patience.Start();
        }
    }

    private void Stop()
    {
        _patience.Stop();
        if (Keyboard.FocusedElement is Visual field && BlinkingIn(field) is { } clock)
        {
            // A new layout of the text also starts it again.
            clock.CurrentStateInvalidated -= OnStateChanged;
            clock.CurrentStateInvalidated += OnStateChanged;
            clock.Controller?.Stop(); // which leaves the cursor visible
        }
    }

    private void OnStateChanged(object? sender, EventArgs e)
    {
        if (sender is Clock { CurrentState: ClockState.Active })
        {
            StartOver();
        }
    }

    private static TimeSpan? ChosenInWindows() =>
        SystemParametersInfoW(GetCaretTimeout, 0, out var milliseconds, 0) && milliseconds is > 0 and < int.MaxValue ? TimeSpan.FromMilliseconds(milliseconds) : null;

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SystemParametersInfoW(uint action, uint size, out uint value, uint flags);
}
