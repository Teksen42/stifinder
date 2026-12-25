using System.Windows.Controls;
using System.Windows.Interop;
using Stifinder.App.Controls;
using Stifinder.Core.Model;

namespace Stifinder.App.Tests;

public sealed class EditorButtonsTests
{
    /// <summary>The buttons only stand next to folders, so Claude Code is always one of them.</summary>
    [Fact]
    public void A_folder_can_be_opened_in_every_editor() => UiThread.Run(() =>
    {
        using var setup = new DemoSetup();
        var buttons = new EditorButtons { Path = DemoSetup.User + @"\Documents\GitHub\boligradar", Actions = setup.Main.Actions };
        using var window = new HwndSource(new HwndSourceParameters("test") { Width = 300, Height = 60, WindowStyle = 0 }) { RootVisual = buttons };
        buttons.UpdateLayout();

        Assert.Equal(setup.Main.Actions.Editors.Select(editor => editor.Id), buttons.Children.Cast<Button>().Select(button => (string)button.Tag));
        Assert.Contains(IEditors.ClaudeApp, buttons.Children.Cast<Button>().Select(button => (string)button.Tag));
        return Task.CompletedTask;
    });
}
