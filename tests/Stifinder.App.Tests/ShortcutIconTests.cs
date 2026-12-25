using Stifinder.App.Platform;

namespace Stifinder.App.Tests;

/// <summary>
/// A shortcut names the file its icon is in. When that file is on another computer, Windows goes there to fetch it and
/// logs on with the user's name and a hash of the password on the way. Showing the shortcut in a list is enough.
/// </summary>
public sealed class ShortcutIconTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("stifinder-ikon-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Theory]
    [InlineData(@"C:\Windows\System32\shell32.dll", true)]
    [InlineData(@"%SystemRoot%\System32\shell32.dll", true)]
    [InlineData(@"\\192.0.2.1\del\ikon.ico", false)]
    [InlineData(@"//192.0.2.1/del/ikon.ico", false)]
    [InlineData(@"\\?\UNC\192.0.2.1\del\ikon.ico", false)]
    [InlineData(@"\\.\UNC\192.0.2.1\del\ikon.ico", false)]
    [InlineData(@"\\192.0.2.1@80\del\ikon.ico", false)]
    [InlineData(@"file://192.0.2.1/del/ikon.ico", false)]
    [InlineData(@"ikon.ico", false)] // looked up in whatever folder Windows stands in
    [InlineData("", false)]
    public void Only_a_file_on_this_computer_counts_as_a_place_for_an_icon(string place, bool expected) =>
        Assert.Equal(expected, ShortcutIcon.IsOnThisComputer(place));

    [Fact]
    public void A_web_shortcut_with_its_icon_on_another_computer_gets_the_ordinary_icon()
    {
        var hostile = Write("faktura.url", "[InternetShortcut]\r\nURL=https://example.com/\r\nIconIndex=0\r\nIconFile=\\\\192.0.2.1\\del\\ikon.ico\r\n");
        var spaced = Write("faktura2.url", "[InternetShortcut]\r\nURL=https://example.com/\r\n  iconfile = \\\\192.0.2.1\\del\\ikon.ico\r\n");
        var toFile = Write("faktura3.url", "[InternetShortcut]\r\nURL=file://192.0.2.1/del/program.exe\r\n");
        var plain = Write("side.url", "[InternetShortcut]\r\nURL=https://example.com/\r\n");
        var local = Write("side2.url", "[InternetShortcut]\r\nURL=https://example.com/\r\nIconFile=C:\\Windows\\System32\\shell32.dll\r\nIconIndex=3\r\n");

        Assert.False(ShortcutIcon.MayAskWindows(hostile));
        Assert.False(ShortcutIcon.MayAskWindows(spaced));
        Assert.False(ShortcutIcon.MayAskWindows(toFile));
        Assert.True(ShortcutIcon.MayAskWindows(plain));
        Assert.True(ShortcutIcon.MayAskWindows(local));
    }

    [Fact]
    public void A_web_shortcut_written_in_two_byte_letters_is_read_too()
    {
        var path = Path.Combine(_folder, "bred.url");
        File.WriteAllText(path, "[InternetShortcut]\r\nURL=https://example.com/\r\nIconFile=\\\\192.0.2.1\\del\\ikon.ico\r\n", System.Text.Encoding.Unicode);

        Assert.False(ShortcutIcon.MayAskWindows(path));
    }

    [Fact]
    public void A_shortcut_with_its_icon_on_another_computer_gets_the_ordinary_icon()
    {
        var hostile = Path.Combine(_folder, "kontrakt.lnk");
        var honest = Path.Combine(_folder, "notesblok.lnk");
        var own = Path.Combine(_folder, "egen.lnk");
        ShortcutIcon.Write(hostile, @"C:\Windows\notepad.exe", @"\\192.0.2.1\del\ikon.ico");
        ShortcutIcon.Write(honest, @"C:\Windows\notepad.exe", null);
        ShortcutIcon.Write(own, @"C:\Windows\notepad.exe", @"%SystemRoot%\System32\shell32.dll");

        Assert.False(ShortcutIcon.MayAskWindows(hostile));
        Assert.True(ShortcutIcon.MayAskWindows(honest));
        Assert.True(ShortcutIcon.MayAskWindows(own));
    }

    [Fact]
    public void A_file_that_only_calls_itself_a_shortcut_gets_the_ordinary_icon()
    {
        Assert.False(ShortcutIcon.MayAskWindows(Write("tom.lnk", "")));
        Assert.False(ShortcutIcon.MayAskWindows(Write("vrøvl.lnk", new string('x', 500))));
        Assert.False(ShortcutIcon.MayAskWindows(Path.Combine(_folder, "findes ikke.lnk")));
    }

    [Theory]
    [InlineData("program.exe", true)]
    [InlineData("billede.ico", true)]
    [InlineData("brev.pdf", true)]
    public void Other_files_are_not_looked_into(string name, bool expected) =>
        Assert.Equal(expected, ShortcutIcon.MayAskWindows(Write(name, "x")));

    private string Write(string name, string content)
    {
        var path = Path.Combine(_folder, name);
        File.WriteAllText(path, content);
        return path;
    }
}
