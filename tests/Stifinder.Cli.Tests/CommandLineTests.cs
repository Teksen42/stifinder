using Stifinder.Cli.Commands;

namespace Stifinder.Cli.Tests;

public sealed class CommandLineTests
{
    private static readonly CommandSpec Spec = new(
        "proev",
        "<ting>",
        "En prøve.",
        "",
        [
            new OptionSpec("--mappe", "sti", "En mappe.", Repeats: true),
            new OptionSpec("--antal", "tal", "Hvor mange."),
            new OptionSpec("--udfoer", null, "Gør det."),
        ],
        MinValues: 0,
        MaxValues: 1,
        (_, _) => Task.FromResult(0));

    [Fact]
    public void Values_and_options_can_come_in_any_order()
    {
        var arguments = CommandArguments.Parse(Spec, ["--antal", "5", "noget", "--udfoer"]);

        Assert.Equal(["noget"], arguments.Values);
        Assert.Equal(5, arguments.Number("--antal", 10, 1, 100));
        Assert.True(arguments.Has("--udfoer"));
    }

    [Fact]
    public void A_repeated_option_keeps_every_value()
    {
        var arguments = CommandArguments.Parse(Spec, ["--mappe", "a", "--mappe=b c"]);

        Assert.Equal(["a", "b c"], arguments.All("--mappe"));
    }

    [Theory]
    [InlineData("--udfør")]
    [InlineData("--UDFØR")]
    [InlineData("--udfoer")]
    public void Options_may_be_written_with_danish_letters(string option) =>
        Assert.True(CommandArguments.Parse(Spec, [option]).Has("--udfoer"));

    [Fact]
    public void After_two_dashes_everything_is_a_value() =>
        Assert.Equal(["--udfoer"], CommandArguments.Parse(Spec, ["--", "--udfoer"]).Values);

    [Theory]
    [InlineData("--findesikke")]
    [InlineData("--antal")]
    [InlineData("--udfoer=ja")]
    [InlineData("--antal", "1", "--antal", "2")]
    [InlineData("en", "to")]
    public void Wrong_use_is_explained(params string[] arguments) =>
        Assert.NotEmpty(Assert.Throws<UsageException>(() => CommandArguments.Parse(Spec, arguments)).Message);

    [Fact]
    public void An_option_does_not_swallow_the_next_option() =>
        Assert.Throws<UsageException>(() => CommandArguments.Parse(Spec, ["--antal", "--udfoer"]));

    [Theory]
    [InlineData("nul")]
    [InlineData("0")]
    [InlineData("101")]
    [InlineData("1,5")]
    public void A_number_outside_the_limits_is_wrong_use(string number) =>
        Assert.Throws<UsageException>(() => CommandArguments.Parse(Spec, ["--antal", number]).Number("--antal", 10, 1, 100));

    [Fact]
    public void Too_few_values_is_wrong_use() =>
        Assert.Throws<UsageException>(() => CommandArguments.Parse(Spec with { MinValues = 1 }, []));
}
