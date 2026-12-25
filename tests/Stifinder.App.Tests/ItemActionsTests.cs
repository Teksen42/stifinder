using System.ComponentModel;
using Stifinder.App.Demo;
using Stifinder.App.Files;
using Stifinder.App.ViewModels;
using Stifinder.Core.Model;

namespace Stifinder.App.Tests;

/// <summary>What is said when something cannot be done: in Danish, and never that it went well.</summary>
public sealed class ItemActionsTests
{
    private readonly FakeHost _host = new();
    private readonly BrokenShell _shell = new();

    [Fact]
    public async Task What_the_core_has_written_for_the_user_is_shown_however_long_it_is()
    {
        var text = "Papirkurven er for fuld. " + new string('x', 300);
        _shell.Error = new IOException(text);

        await Create().OpenFileAsync(@"C:\a.txt");

        Assert.Equal(text, _host.Messages.Single());
    }

    [Fact]
    public async Task What_windows_says_in_english_stays_in_the_log()
    {
        _shell.Error = new Win32Exception("Class not registered");
        await Create().OpenFileAsync(@"C:\a.txt");
        _shell.Error = new UnauthorizedAccessException("Access to the path 'C:\\a.txt' is denied.");
        await Create().ShowInExplorerAsync(@"C:\a.txt");

        Assert.Equal(["Filen kunne ikke åbnes. Prøv igen om lidt.", "Windows' Stifinder kunne ikke åbnes. Prøv igen om lidt."], _host.Messages);
    }

    [Fact]
    public void A_path_that_was_not_copied_is_not_said_to_be()
    {
        Create(new BusyClipboard()).CopyPaths([@"C:\a.txt"]);

        Assert.Equal("Stien blev ikke kopieret. Prøv igen om lidt.", _host.Messages.Single());
    }

    [Fact]
    public void A_message_with_a_button_stays_long_enough_to_reach_it()
    {
        Assert.InRange(ToastViewModel.TimeFor("Stien er kopieret", hasAction: false).TotalSeconds, 3, 6);
        Assert.InRange(ToastViewModel.TimeFor("“rapport.docx” er flyttet", hasAction: true).TotalSeconds, 12, 20);
    }

    private ItemActions Create(IFileClipboard? clipboard = null) => new(new DemoWorld(), _shell, _shell, clipboard ?? new DemoClipboard(), _ => { }, _host);

    private sealed class BrokenShell : IShellActions, IEditors
    {
        public Exception Error { get; set; } = new IOException();

        public IReadOnlyList<EditorInfo> Installed => [];

        public void Open(string path) => throw Error;

        public void Open(string editorId, string path) => throw Error;

        public void OpenWith(string path) => throw Error;

        public void ShowInExplorer(string path) => throw Error;

        public void OpenTerminal(string folder) => throw Error;

        public void ShowProperties(string path, nint owner) => throw Error;
    }

    private sealed class BusyClipboard : IFileClipboard
    {
        public void Set(IReadOnlyList<string> paths, bool cut) => throw new Win32Exception("OpenClipboard Failed");

        public ClipboardFiles? Get() => throw new Win32Exception("OpenClipboard Failed");

        public void SetText(string text) => throw new Win32Exception("OpenClipboard Failed");

        public void Clear() => throw new Win32Exception("OpenClipboard Failed");
    }
}
