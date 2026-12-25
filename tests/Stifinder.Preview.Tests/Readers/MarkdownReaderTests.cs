using Stifinder.Preview.Content;
using Stifinder.Preview.Readers;

namespace Stifinder.Preview.Tests.Readers;

public sealed class MarkdownReaderTests
{
    private static string TextOf(DocBlock block) => string.Concat(block.Spans.Select(span => span.Text));

    [Fact]
    public void Headings_paragraphs_and_rules()
    {
        var blocks = MarkdownReader.Read("# Stifinder #\n\nEn linje\nog en til.\n\n---\n\nUnder\n=====\n### Tre");

        Assert.Equal([BlockKind.Heading, BlockKind.Paragraph, BlockKind.Rule, BlockKind.Heading, BlockKind.Heading], blocks.Select(b => b.Kind));
        Assert.Equal("Stifinder", TextOf(blocks[0]));
        Assert.Equal(1, blocks[0].Level);
        Assert.Equal("En linje og en til.", TextOf(blocks[1]));
        Assert.Equal("Under", TextOf(blocks[3]));
        Assert.Equal(3, blocks[4].Level);
    }

    [Fact]
    public void Lists_have_markers_and_levels()
    {
        var blocks = MarkdownReader.Read("- en\n  - to\n1. først\n2) så\n- [x] gjort\n- [ ] mangler");

        Assert.All(blocks, block => Assert.Equal(BlockKind.ListItem, block.Kind));
        Assert.Equal(["•", "•", "1.", "2.", "☑", "☐"], blocks.Select(b => b.Marker));
        Assert.Equal([0, 1, 0, 0, 0, 0], blocks.Select(b => b.Level));
        Assert.Equal("gjort", TextOf(blocks[4]));
    }

    [Fact]
    public void Styles_inside_a_line()
    {
        var spans = MarkdownReader.Read("Det er **fedt**, *kursivt*, `kode *x*` og ~~væk~~, men ikke snake_case_navn eller 2 * 3 * 4.")[0].Spans;

        Assert.Contains(spans, span => span is { Text: "fedt", Style: SpanStyle.Bold });
        Assert.Contains(spans, span => span is { Text: "kursivt", Style: SpanStyle.Italic });
        Assert.Contains(spans, span => span is { Text: "kode *x*", Style: SpanStyle.Code });
        Assert.Contains(spans, span => span is { Text: "væk", Style: SpanStyle.Strike });
        Assert.Contains(spans, span => span.Text.Contains("snake_case_navn", StringComparison.Ordinal) && span.Text.Contains("2 * 3 * 4.", StringComparison.Ordinal));
    }

    [Fact]
    public void Only_web_links_are_links()
    {
        var spans = MarkdownReader.Read("[ok](https://example.com/a) [ond](file:///C:/x.exe) [js](javascript:alert(1)) [sti](\\\\server\\x) ![Et billede](https://example.com/p.png) <https://example.com>")[0].Spans;

        Assert.Equal("https://example.com/a", spans.Single(span => span.Text == "ok").Link);
        Assert.Null(spans.Single(span => span.Text.Contains("ond", StringComparison.Ordinal)).Link);
        Assert.Equal(2, spans.Count(span => span.Link is not null));
        Assert.Contains("Et billede", string.Concat(spans.Select(span => span.Text)), StringComparison.Ordinal);
    }

    [Fact]
    public void Code_blocks_keep_their_lines()
    {
        var blocks = MarkdownReader.Read("```cs\nvar x = 1;\n  # ikke en overskrift\n```\nefter");

        Assert.Equal(BlockKind.Code, blocks[0].Kind);
        Assert.Equal("var x = 1;\n  # ikke en overskrift", TextOf(blocks[0]));
        Assert.Equal("cs", blocks[0].Marker);
        Assert.Equal("efter", TextOf(blocks[1]));
    }

    [Fact]
    public void Tables_become_rows()
    {
        var blocks = MarkdownReader.Read("| Fag | ECTS |\n|:---|---:|\n| P3 | **15** |\n| a \\| b | 5 |");

        Assert.Equal([BlockKind.TableRow, BlockKind.TableRow, BlockKind.TableRow], blocks.Select(b => b.Kind));
        Assert.True(blocks[0].IsTableHead);
        Assert.Equal("Fag", blocks[0].Cells![0][0].Text);
        Assert.Equal(SpanStyle.Bold, blocks[1].Cells![1][0].Style);
        Assert.Equal("a | b", blocks[2].Cells![0][0].Text);
    }

    [Fact]
    public void Quotes_html_and_front_matter()
    {
        var blocks = MarkdownReader.Read("---\ntitle: x\n---\n> citat\n> mere\n\n<p align=\"center\"><b>Hej</b></p>\n<!-- skjult\nstadig -->\nx < 3 og y > 2");

        Assert.Equal(BlockKind.Code, blocks[0].Kind);
        Assert.Equal(BlockKind.Quote, blocks[1].Kind);
        Assert.Equal("citat mere", TextOf(blocks[1]));
        var rest = string.Join('\n', blocks.Skip(2).Select(TextOf));
        Assert.Contains("Hej", rest, StringComparison.Ordinal);
        Assert.DoesNotContain("align", rest, StringComparison.Ordinal);
        Assert.DoesNotContain("skjult", rest, StringComparison.Ordinal);
        Assert.Contains("x < 3 og y > 2", rest, StringComparison.Ordinal);
    }

    [Fact]
    public void Hostile_text_is_read_in_reasonable_time()
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        foreach (var piece in new[] { "*a", "[", "**", "`", "<", "![](", "_a_", "> ", "| ", "~~", "\\", "[a](" })
        {
            Assert.NotNull(MarkdownReader.Read(string.Concat(Enumerable.Repeat(piece, 200_000 / piece.Length))));
            Assert.NotNull(MarkdownReader.Read(string.Concat(Enumerable.Repeat(piece + "\n", 50_000))));
        }

        Assert.True(watch.ElapsedMilliseconds < 8000, $"{watch.ElapsedMilliseconds} ms");
    }
}
