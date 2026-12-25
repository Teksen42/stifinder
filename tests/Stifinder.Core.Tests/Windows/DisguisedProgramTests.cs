using Stifinder.Core.Windows;

namespace Stifinder.Core.Tests.Windows;

/// <summary>A program with a name that makes it look like a document. Opening it runs it.</summary>
public sealed class DisguisedProgramTests
{
    [Theory]
    [InlineData("Kontrakt Novafikt.pdf.exe")]
    [InlineData("Kontrakt Novafikt.PDF.LNK")]
    [InlineData("faktura.docx.js")]
    [InlineData("billede.jpg.scr")]
    [InlineData("regnskab.xlsx.url")]
    [InlineData("lønseddel.pdf .exe")] // a space before the real ending
    [InlineData("lønseddel.pdf                                        .exe")] // and a lot of them, so the ending is out of sight
    [InlineData("kontrakt\u202Efdp.exe")] // shown as "kontraktexe.pdf": the rest of the name is written from right to left
    [InlineData("kontrakt\u2066.cmd")]
    [InlineData("notat.txt.hta")]
    [InlineData("ferie.mp4.bat")]
    public void A_program_dressed_up_as_a_document_is_seen_through(string name) => Assert.True(DisguisedProgram.Is(name));

    [Theory]
    [InlineData("Kontrakt Novafikt.pdf")]
    [InlineData("installer.exe")] // a program that says so
    [InlineData("Visual Studio Code.lnk")]
    [InlineData("start.bat")]
    [InlineData("rapport.v2.final.docx")]
    [InlineData("arkiv.tar.gz")]
    [InlineData("setup-1.2.3.exe")]
    [InlineData("node.js.exe")] // a program inside a program is no document
    [InlineData("noter\u202Efdp.txt")] // odd, but it only opens in an editor
    [InlineData("uden endelse")]
    [InlineData("")]
    public void An_honest_name_is_left_alone(string name) => Assert.False(DisguisedProgram.Is(name));

    [Fact]
    public void The_name_is_shown_the_way_it_is_written_and_not_the_way_it_was_dressed_up()
    {
        Assert.Equal("kontraktfdp.exe", DisguisedProgram.PlainName("kontrakt\u202Efdp.exe"));
        Assert.Equal("lønseddel.pdf .exe", DisguisedProgram.PlainName("lønseddel.pdf                    .exe"));
    }
}
