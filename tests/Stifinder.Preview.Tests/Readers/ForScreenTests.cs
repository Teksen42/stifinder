using Stifinder.Preview.Content;
using Stifinder.Preview.Readers;

namespace Stifinder.Preview.Tests.Readers;

public sealed class ForScreenTests
{
    private const string Vietnamese = "Tiếng Việt, nai\u0308ve, שָׁלוֹם, नमस्ते, 👨‍👩‍👧‍👦 og æøå";

    [Fact]
    public void Ordinary_text_is_left_alone()
    {
        Assert.Same(Vietnamese, ForScreen.Text(Vietnamese));
        Assert.Same(Vietnamese, ForScreen.Name(Vietnamese));
        DocBlock[] blocks = [new(BlockKind.Paragraph, [new DocSpan("a"), new DocSpan("b", SpanStyle.Bold)]), new(BlockKind.Rule, []), new(BlockKind.TableRow, []) { Cells = [[new DocSpan("x")]], IsTableHead = true }];
        var shown = ForScreen.Blocks(blocks);
        Assert.Equal(blocks.Select(block => (block.Kind, block.IsTableHead)), shown.Select(block => (block.Kind, block.IsTableHead)));
        Assert.Equal(blocks[0].Spans, shown[0].Spans);
        Assert.Equal("x", shown[2].Cells![0][0].Text);
    }

    [Theory]
    [InlineData('\u0301')] // an accent
    [InlineData('\u20DD')] // a circle around the letter
    [InlineData('\u200D')] // joins two signs into one
    public void Marks_on_one_letter_come_to_an_end(char mark)
    {
        var shown = ForScreen.Text("a" + new string(mark, 100_000) + "b" + mark);
        Assert.InRange(shown.Length, 5, 40);
        Assert.StartsWith("a" + mark, shown, StringComparison.Ordinal);
        Assert.EndsWith("b" + mark, shown, StringComparison.Ordinal);
    }

    [Fact]
    public void Marks_spread_over_many_pieces_count_as_one_run()
    {
        var spans = Enumerable.Range(0, 5000).Select(i => new DocSpan("\u0301", i % 2 == 0 ? SpanStyle.Bold : SpanStyle.None)).Prepend(new DocSpan("a")).ToList();
        var block = Assert.Single(ForScreen.Blocks([new DocBlock(BlockKind.Paragraph, spans)]));
        Assert.InRange(block.Spans.Count, 2, 20);
    }

    [Fact]
    public void A_long_paragraph_becomes_several_with_the_same_text()
    {
        var text = string.Concat(Enumerable.Range(0, 20_000).Select(i => $"ord{i} "));
        var blocks = ForScreen.Blocks([new DocBlock(BlockKind.ListItem, [new DocSpan(text, SpanStyle.Italic, "https://example.com/")], 2, "1.")]);

        Assert.InRange(blocks.Count, 10, 100);
        Assert.Equal(text, string.Concat(blocks.SelectMany(block => block.Spans).Select(span => span.Text)));
        Assert.All(blocks, block => Assert.Equal((BlockKind.ListItem, 2), (block.Kind, block.Level)));
        Assert.All(blocks, block => Assert.All(block.Spans, span => Assert.Equal((SpanStyle.Italic, "https://example.com/"), (span.Style, span.Link))));
        Assert.All(blocks.SkipLast(1), block => Assert.EndsWith(" ", block.Spans[^1].Text, StringComparison.Ordinal)); // between two words
        Assert.Equal("1.", blocks[0].Marker);
        Assert.All(blocks.Skip(1), block => Assert.Equal("", block.Marker)); // one item, one number
    }

    [Fact]
    public void A_paragraph_that_changes_its_look_all_the_time_becomes_plain()
    {
        var spans = Enumerable.Range(0, 10_000).Select(i => new DocSpan("a", i % 2 == 0 ? SpanStyle.Bold : SpanStyle.None)).ToList();
        var blocks = ForScreen.Blocks([new DocBlock(BlockKind.Paragraph, spans)]);
        Assert.Equal(10_000, blocks.Sum(block => block.Spans.Sum(span => span.Text.Length)));
        Assert.InRange(blocks.Count, 3, 5);
        Assert.All(blocks, block => Assert.InRange(block.Spans.Count, 1, 102));
    }

    [Fact]
    public void Pieces_that_look_the_same_become_one()
    {
        // Word cuts a sentence into pieces wherever it was edited.
        DocSpan[] spans = [new("Hus"), new("leje"), new(" pr. "), new("måned", SpanStyle.Bold), new("en", SpanStyle.Bold)];
        var block = Assert.Single(ForScreen.Blocks([new DocBlock(BlockKind.Paragraph, spans)]));
        Assert.Equal([new DocSpan("Husleje pr. "), new DocSpan("måneden", SpanStyle.Bold)], block.Spans);
    }

    [Fact]
    public void A_letter_of_two_halves_is_not_cut_in_two()
    {
        var blocks = ForScreen.Blocks([new DocBlock(BlockKind.Paragraph, [new DocSpan("a" + string.Concat(Enumerable.Repeat("\U0001F600", 10_000)))])]);
        Assert.True(blocks.Count > 1);
        Assert.All(blocks, block => Assert.False(char.IsLowSurrogate(block.Spans[0].Text[0])));
    }

    [Fact]
    public void A_cell_and_a_name_are_cut()
    {
        var row = new DocBlock(BlockKind.TableRow, []) { Cells = [[new DocSpan(new string('a', 100_000)), new DocSpan("b")], [new DocSpan("kort")]] };
        var cells = Assert.Single(ForScreen.Blocks([row])).Cells!;
        Assert.InRange(cells[0].Sum(span => span.Text.Length), 1000, 3000);
        Assert.Equal("…", cells[0][^1].Text);
        Assert.Equal("kort", Assert.Single(cells[1]).Text);

        var name = ForScreen.Name(new string('a', 60_000) + ".txt");
        Assert.InRange(name.Length, 200, 400);
        Assert.Contains("…", name, StringComparison.Ordinal);
        Assert.EndsWith(".txt", name, StringComparison.Ordinal); // the end tells what it is
    }
}
