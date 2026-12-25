using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using Stifinder.App.Controls;

namespace Stifinder.App.Tests;

public sealed class ListKeysTests
{
    [Theory]
    [InlineData(typeof(FileList), Key.Left)]
    [InlineData(typeof(FileList), Key.Right)]
    [InlineData(typeof(FileList), Key.Up)]
    [InlineData(typeof(ListBox), Key.Left)]
    [InlineData(typeof(ListBox), Key.Right)]
    [InlineData(typeof(ListBox), Key.Up)]
    public void A_list_leaves_Alt_and_an_arrow_to_the_window(Type kind, Key arrow) => UiThread.Run(() =>
    {
        RuntimeHelpers.RunClassConstructor(typeof(App).TypeHandle); // as when the program starts, before the first list is made
        var list = (ListBox)Activator.CreateInstance(kind, nonPublic: true)!;
        using var source = new HwndSource(new HwndSourceParameters("aldrig vist") { WindowStyle = 0 }) { RootVisual = list };

        // Windows sends a key together with Alt as a system key, and only WPF itself can make one.
        var press = new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, arrow) { RoutedEvent = Keyboard.KeyDownEvent };
        typeof(KeyEventArgs).GetMethod("MarkSystem", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(press, null);
        list.RaiseEvent(press);

        Assert.Equal((Key.System, arrow), (press.Key, press.SystemKey));
        Assert.False(press.Handled);
        return Task.CompletedTask;
    });
}
