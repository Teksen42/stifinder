using Stifinder.Core.Model;
using Stifinder.Core.Windows;

namespace Stifinder.Core.Tests.Windows;

public sealed class StartArgumentsParserTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void No_arguments_open_the_window()
    {
        Assert.Equal(new StartArguments(StartMode.Window), StartArgumentsParser.Parse([]));
    }

    [Fact]
    public void A_folder_opens_the_window_there()
    {
        Assert.Equal(new StartArguments(StartMode.Window, _temp.Path), StartArgumentsParser.Parse([_temp.Path]));
    }

    [Fact]
    public void A_file_on_its_own_is_shown_in_its_folder()
    {
        var file = _temp.Write("kontrakt.pdf");

        Assert.Equal(new StartArguments(StartMode.ShowItem, file), StartArgumentsParser.Parse([file]));
    }

    [Fact]
    public void A_folder_that_does_not_exist_opens_the_window_without_a_folder()
    {
        Assert.Equal(new StartArguments(StartMode.Window), StartArgumentsParser.Parse([_temp.Combine("væk")]));
    }

    [Theory]
    [InlineData("--baggrund", StartMode.Background)]
    [InlineData("--BAGGRUND", StartMode.Background)]
    public void Background_starts_hidden(string argument, StartMode expected)
    {
        Assert.Equal(new StartArguments(expected), StartArgumentsParser.Parse([argument]));
    }

    [Theory]
    [InlineData("vscode", "vscode")]
    [InlineData("IntelliJ", "intellij")]
    public void Editor_has_an_id_and_a_path(string typed, string expected)
    {
        Assert.Equal(
            new StartArguments(StartMode.Editor, _temp.Path, expected),
            StartArgumentsParser.Parse(["--editor", typed, _temp.Path]));
    }

    [Fact]
    public void Show_and_tidy_take_a_path()
    {
        var file = _temp.Write("a.txt");

        Assert.Equal(new StartArguments(StartMode.ShowItem, file), StartArgumentsParser.Parse(["--vis", file]));
        Assert.Equal(new StartArguments(StartMode.Tidy, _temp.Path), StartArgumentsParser.Parse(["--ryd-op", _temp.Path]));
    }

    [Fact]
    public void An_item_that_is_gone_is_kept_so_the_window_can_say_so()
    {
        var gone = _temp.Combine("væk.txt");

        Assert.Equal(new StartArguments(StartMode.ShowItem, gone), StartArgumentsParser.Parse(["--vis", gone]));
    }

    [Fact]
    public void Demo_can_stand_alone_or_with_something_else()
    {
        Assert.Equal(new StartArguments(StartMode.Window, Demo: true), StartArgumentsParser.Parse(["--demo"]));
        Assert.Equal(new StartArguments(StartMode.Tidy, _temp.Path, Demo: true), StartArgumentsParser.Parse(["--ryd-op", _temp.Path, "--demo"]));
        Assert.Equal(new StartArguments(StartMode.Background, Demo: true), StartArgumentsParser.Parse(["--demo", "--baggrund"]));
    }

    [Fact]
    public void Unknown_arguments_are_skipped()
    {
        Assert.Equal(new StartArguments(StartMode.Window, _temp.Path), StartArgumentsParser.Parse(["--findes-ikke", _temp.Path]));
        Assert.Equal(new StartArguments(StartMode.Window), StartArgumentsParser.Parse(["", "   "]));
    }

    [Theory]
    [InlineData("--editor")]
    [InlineData("--editor", "vscode")]
    [InlineData("--vis")]
    [InlineData("--ryd-op")]
    [InlineData("--ryd-op", "--demo")]
    public void A_missing_path_opens_the_window(params string[] arguments)
    {
        Assert.Equal(StartMode.Window, StartArgumentsParser.Parse(arguments).Mode);
    }

    /// <summary>"%V" for a drive is "C:\", where C# reads \" as a quote that belongs to the text and gives C:".</summary>
    [Fact]
    public void A_drive_from_the_right_click_menu_keeps_its_backslash()
    {
        Assert.Equal(new StartArguments(StartMode.Window, @"C:\"), StartArgumentsParser.Parse(["C:\""]));
        Assert.Equal(new StartArguments(StartMode.Editor, @"C:\", "vscode"), StartArgumentsParser.Parse(["--editor", "vscode", "C:\""]));
        Assert.Equal(new StartArguments(StartMode.Window, @"C:\"), StartArgumentsParser.Parse(["C:"]));
    }

    [Fact]
    public void Arguments_swallowed_by_a_stray_quote_are_found_again()
    {
        Assert.Equal(new StartArguments(StartMode.ShowItem, _temp.Path, Demo: true), StartArgumentsParser.Parse(["--vis", _temp.Path + "\" --demo"]));
    }

    [Fact]
    public void Quotes_and_a_trailing_backslash_are_removed()
    {
        Assert.Equal(new StartArguments(StartMode.Tidy, _temp.Path), StartArgumentsParser.Parse(["--ryd-op", $"\"{_temp.Path}\\\""]));
        Assert.Equal(new StartArguments(StartMode.Tidy, _temp.Path), StartArgumentsParser.Parse(["--ryd-op", _temp.Path + "\\"]));
    }

    [Fact]
    public void A_relative_path_becomes_a_full_path()
    {
        var expected = Path.Combine(Environment.CurrentDirectory, "noget");

        Assert.Equal(new StartArguments(StartMode.ShowItem, expected), StartArgumentsParser.Parse(["--vis", "noget"]));
        Assert.Equal(new StartArguments(StartMode.Window, Environment.CurrentDirectory), StartArgumentsParser.Parse(["."]));
    }

    [Fact]
    public void A_path_with_spaces_works_even_without_quotes()
    {
        var file = _temp.Write(@"min mappe\min fil æøå.txt");

        Assert.Equal(new StartArguments(StartMode.ShowItem, file), StartArgumentsParser.Parse(["--vis", file]));
        Assert.Equal(new StartArguments(StartMode.ShowItem, file), StartArgumentsParser.Parse(["--vis", .. file.Split(' ')]));
    }

    [Fact]
    public void The_first_of_several_items_that_exist_wins()
    {
        var first = _temp.Write("a.txt");
        var second = _temp.Write("b.txt");

        Assert.Equal(new StartArguments(StartMode.ShowItem, first), StartArgumentsParser.Parse(["--vis", first, second]));
    }

    [Fact]
    public void Text_that_cannot_be_a_path_does_not_stop_the_start()
    {
        Assert.Equal(new StartArguments(StartMode.Window), StartArgumentsParser.Parse(["a\0b"]));
        Assert.Equal(StartMode.Window, StartArgumentsParser.Parse(["--vis", "\""]).Mode);
    }

    [Theory]
    [InlineData("--installer-menu", InstallerCommand.InstallMenu)]
    [InlineData("--Fjern-Menu", InstallerCommand.RemoveMenu)]
    public void The_installer_has_commands_of_its_own(string argument, InstallerCommand expected)
    {
        Assert.Equal(expected, StartArgumentsParser.ParseInstallerCommand([argument]));
    }

    [Fact]
    public void Ordinary_arguments_are_not_installer_commands()
    {
        Assert.Null(StartArgumentsParser.ParseInstallerCommand([]));
        Assert.Null(StartArgumentsParser.ParseInstallerCommand([_temp.Path]));
        Assert.Null(StartArgumentsParser.ParseInstallerCommand(["--vis", "--installer-menu"]));
    }
}
