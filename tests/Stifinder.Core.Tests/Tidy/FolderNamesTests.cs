using Stifinder.Core.Tests.Indexing;
using Stifinder.Core.Tidy;

namespace Stifinder.Core.Tests.Tidy;

public sealed class FolderNamesTests
{
    [Theory]
    [InlineData("Novafikt", "Novafikt")]
    [InlineData("  Løn   og  skat. ", "Løn og skat")]
    [InlineData("Studie/P3", "Studie")]
    [InlineData(@"Studie\P3", "Studie")]
    [InlineData("Rejser: Tyrkiet?", "Rejser Tyrkiet")]
    [InlineData(".git", "git")]
    [InlineData("Bil\u202Eleder\u0007", "Billeder")]
    [InlineData("C++ opgaver", "C++ opgaver")]
    public void A_folder_name_is_cleaned(string raw, string expected) => Assert.Equal(expected, FolderNames.Clean(raw));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("..")]
    [InlineData("...")]
    [InlineData(@"..\..\Windows")]
    [InlineData("Billeder/../..")]
    [InlineData(@"C:\Windows")]
    [InlineData(@"\\server\deling")]
    [InlineData("/etc")]
    [InlineData("CON")]
    [InlineData("nul.txt")]
    [InlineData("com1")]
    [InlineData("LPT9 ")]
    [InlineData("$Recycle.Bin")]
    [InlineData("---")]
    [InlineData("R.{645FF040-5081-101B-9F08-00AA002F954E}")] // Windows opens the Recycle Bin instead of this folder.
    [InlineData("Kontrolpanel .{21ec2020-3aea-1069-a2dd-08002b30309d}")]
    [InlineData("{billeder}")]
    public void A_name_that_cannot_be_trusted_is_dropped(string? raw) => Assert.Null(FolderNames.Clean(raw));

    [Theory]
    [MemberData(nameof(CprSpellings.Always), MemberType = typeof(CprSpellings))]
    [MemberData(nameof(CprSpellings.WhenSent), MemberType = typeof(CprSpellings))]
    public void A_name_with_a_cpr_number_is_dropped(string number) => Assert.Null(FolderNames.Clean("Alma " + number));

    [Fact]
    public void A_long_name_is_cut_at_a_word_and_an_absurd_one_is_dropped()
    {
        var cut = FolderNames.Clean("Kvitteringer og fakturaer fra alle mulige forskellige butikker");

        Assert.Equal("Kvitteringer og fakturaer fra alle", cut);
        Assert.Null(FolderNames.Clean(new string('a', 500)));
    }

    [Theory]
    [InlineData("Billede", "Billeder")]
    [InlineData("billeder", "Billeder")]
    [InlineData("Fotos", "Billeder")]
    [InlineData("Screenshots", "Skærmbilleder")]
    [InlineData("Praesentation", "Præsentationer")]
    [InlineData("Program", "Programmer")]
    [InlineData("Zip filer", "Zip-filer")]
    [InlineData("Regneark", "Excel")]
    public void A_folder_that_means_the_same_is_reused(string wanted, string there) =>
        Assert.Equal(there, FolderNames.FindExisting(wanted, ["Andet", there]));

    [Theory]
    [InlineData("Billeder", "Skærmbilleder")]
    [InlineData("P3", "P4")]
    [InlineData("Zip-filer", "Arkiv")]
    [InlineData("Novafikt", "Netto")]
    public void A_folder_that_means_something_else_is_not(string wanted, string there) =>
        Assert.Null(FolderNames.FindExisting(wanted, [there]));

    [Theory]
    [InlineData("Billeder", true)]
    [InlineData("P3 ER-diagram og skema til aflevering i januar 2027 (gruppe 7)", true)]
    [InlineData(".config", true)]
    [InlineData("..", false)]
    [InlineData(".", false)]
    [InlineData("", false)]
    [InlineData("a/b", false)]
    [InlineData(@"a\b", false)]
    [InlineData(@"C:\x", false)]
    [InlineData("a:b", false)]
    [InlineData("AUX", false)]
    [InlineData("punktum.", false)]
    [InlineData("mellemrum ", false)]
    [InlineData("R.{645FF040-5081-101B-9F08-00AA002F954E}", false)]
    [InlineData("{billeder}", false)]
    public void Only_a_plain_name_can_be_used_as_a_target(string name, bool usable) => Assert.Equal(usable, FolderNames.IsUsable(name));

    [Fact]
    public void A_long_name_is_never_cut_in_the_middle_of_a_character()
    {
        var name = FolderNames.Clean(new string('a', 39) + "\U0001F40B hvaler");

        Assert.Equal(new string('a', 39), name);
    }

    [Fact]
    public void A_taken_name_gets_a_number()
    {
        using var temp = new TempFolder();
        temp.Write("a.pdf");
        Assert.Equal(temp.Combine("b.pdf"), FolderNames.FreePath(temp.Path, "b.pdf"));
        Assert.Equal(temp.Combine("a (2).pdf"), FolderNames.FreePath(temp.Path, "a.pdf"));

        temp.Write("a (2).pdf");
        Directory.CreateDirectory(temp.Combine("a (3).pdf"));
        Assert.Equal(temp.Combine("a (4).pdf"), FolderNames.FreePath(temp.Path, "a.pdf"));
    }

    [Fact]
    public void The_number_fits_also_when_the_name_is_as_long_as_windows_allows()
    {
        using var temp = new TempFolder();
        var name = new string('a', 251) + ".pdf";
        File.WriteAllText(@"\\?\" + temp.Combine(name), "");

        var free = Path.GetFileName(FolderNames.FreePath(temp.Path, name));

        Assert.EndsWith(" (2).pdf", free, StringComparison.Ordinal);
        Assert.InRange(free.Length, 1, 255);
    }

    [Fact]
    public void Making_room_for_the_number_does_not_cut_a_character_in_half()
    {
        using var temp = new TempFolder();
        var name = new string('a', 246) + "\U0001F40Baaa.pdf"; // 255 in all, and the cut falls inside the whale.
        File.WriteAllText(@"\\?\" + temp.Combine(name), "");

        Assert.Equal(new string('a', 246) + " (2).pdf", Path.GetFileName(FolderNames.FreePath(temp.Path, name)));
    }
}
