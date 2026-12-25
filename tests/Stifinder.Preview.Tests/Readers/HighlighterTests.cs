using Stifinder.Preview.Content;
using Stifinder.Preview.Readers;

namespace Stifinder.Preview.Tests.Readers;

public sealed class HighlighterTests
{
    /// <summary>The coloured pieces of one line, written "kind:text".</summary>
    private static string[] Pieces(CodeLine line) =>
        [.. line.Tokens.Select(token => $"{token.Kind}:{line.Text.Substring(token.Start, token.Length)}")];

    private static IReadOnlyList<CodeLine> Read(string text, string extension) =>
        CodeLines.From(text, Languages.ForExtension(extension));

    [Fact]
    public void CSharp_keywords_strings_numbers_and_comments()
    {
        var line = Read("var x = \"hej\"; // 42", "cs")[0];
        Assert.Equal(["Keyword:var", "Text:\"hej\"", "Comment:// 42"], Pieces(line));
        Assert.Equal(["Keyword:return", "Number:0x1F", "Text:'a'"], Pieces(Read("return 0x1F + 'a' + var1;", "cs")[0]));
    }

    [Fact]
    public void An_escaped_quote_does_not_end_the_string() =>
        Assert.Equal(["Text:\"a\\\"b\"", "Keyword:if"], Pieces(Read("\"a\\\"b\" if", "java")[0]));

    [Fact]
    public void A_block_comment_goes_on_over_several_lines()
    {
        var lines = Read("int a; /* en\nto\ntre */ int b;", "java");
        Assert.Equal(["Keyword:int", "Comment:/* en"], Pieces(lines[0]));
        Assert.Equal(["Comment:to"], Pieces(lines[1]));
        Assert.Equal(["Comment:tre */", "Keyword:int"], Pieces(lines[2]));
    }

    [Fact]
    public void Python_has_hash_comments_and_triple_quotes()
    {
        var lines = Read("def f(): # hej\n    \"\"\"en\n    to\"\"\"\n    pass", "py");
        Assert.Equal(["Keyword:def", "Comment:# hej"], Pieces(lines[0]));
        Assert.Equal(["Text:\"\"\"en"], Pieces(lines[1]));
        Assert.Equal(["Text:    to\"\"\""], Pieces(lines[2]));
        Assert.Equal(["Keyword:pass"], Pieces(lines[3]));
    }

    [Fact]
    public void Json_tells_names_from_values() =>
        Assert.Equal(["Name:\"navn\"", "Text:\"Torben\"", "Name:\"n\"", "Number:-1.5e3", "Name:\"ok\"", "Keyword:true"],
            Pieces(Read("{\"navn\": \"Torben\", \"n\" : -1.5e3, \"ok\": true}", "json")[0]));

    [Fact]
    public void Markup_has_tags_attributes_and_values()
    {
        Assert.Equal(["Keyword:<a", "Name:href", "Text:\"x\"", "Keyword:>", "Keyword:</a", "Keyword:>"],
            Pieces(Read("<a href=\"x\">tekst 12</a>", "html")[0]));
        var lines = Read("<!-- en\nto --><b/>", "xml");
        Assert.Equal(["Comment:<!-- en"], Pieces(lines[0]));
        Assert.Equal(["Comment:to -->", "Keyword:<b", "Keyword:/>"], Pieces(lines[1]));
    }

    [Fact]
    public void Yaml_and_ini_have_names()
    {
        Assert.Equal(["Name:navn", "Text:'x'", "Comment:# note"], Pieces(Read("navn: 'x' # note", "yml")[0]));
        Assert.Equal(["Keyword:[del]"], Pieces(Read("[del]", "ini")[0]));
        Assert.Equal(["Name:port", "Number:8080"], Pieces(Read("port = 8080", "toml")[0]));
    }

    [Fact]
    public void Sql_does_not_care_about_casing() =>
        Assert.Equal(["Keyword:SELECT", "Keyword:from", "Comment:-- alt"], Pieces(Read("SELECT * from t -- alt", "sql")[0]));

    [Fact]
    public void Lines_are_numbered_and_every_kind_of_line_break_counts()
    {
        var lines = Read("a\r\nb\nc\rd", "txt");
        Assert.Equal(["a", "b", "c", "d"], lines.Select(line => line.Text));
        Assert.Equal([1, 2, 3, 4], lines.Select(line => line.Number));
        Assert.Empty(lines[0].Tokens);
    }

    [Fact]
    public void A_very_long_line_is_cut_into_pieces_with_one_number()
    {
        var lines = Read(new string('x', 5000), "js");
        Assert.True(lines.Count >= 3);
        Assert.Equal(5000, lines.Sum(line => line.Text.Length));
        Assert.Equal(1, lines[0].Number);
        Assert.All(lines.Skip(1), line => Assert.Equal(0, line.Number));
    }

    [Theory]
    [InlineData("cs")]
    [InlineData("html")]
    [InlineData("json")]
    [InlineData("py")]
    [InlineData("yml")]
    [InlineData("css")]
    [InlineData("ps1")]
    public void Any_text_gives_tokens_that_lie_inside_the_line(string extension)
    {
        var random = new Random(3);
        const string alphabet = "\"'`/*<>!-#:=[]{}\\ \nabt1._";
        for (var round = 0; round < 200; round++)
        {
            var text = string.Concat(Enumerable.Range(0, 120).Select(_ => alphabet[random.Next(alphabet.Length)]));
            foreach (var line in Read(text, extension))
            {
                var end = 0;
                foreach (var token in line.Tokens)
                {
                    Assert.True(token.Start >= end && token.Length > 0);
                    end = token.Start + token.Length;
                }

                Assert.True(end <= line.Text.Length);
            }
        }
    }

    [Fact]
    public void Two_hundred_kilobytes_of_quotes_is_quick()
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Read(string.Concat(Enumerable.Repeat("\"<!--/*'`", 25_000)), "js");
        Read(string.Concat(Enumerable.Repeat("<a b=\"", 35_000)), "html");
        Assert.True(watch.ElapsedMilliseconds < 2000, $"{watch.ElapsedMilliseconds} ms");
    }
}
