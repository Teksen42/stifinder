using Stifinder.Preview.Readers;

namespace Stifinder.Preview.Tests.Readers;

public sealed class CsvReaderTests
{
    [Fact]
    public void Danish_csv_has_semicolons_and_comma_decimals()
    {
        var sheet = CsvReader.Read("Navn;Beløb;Dato\nHusleje;5.250,50;2026-12-01\nMad;1.900,00;2026-12-02\n", isCut: false);

        Assert.Equal(["Navn", "Beløb", "Dato"], sheet.Header);
        Assert.Equal(2, sheet.Rows.Count);
        Assert.Equal(["Husleje", "5.250,50", "2026-12-01"], sheet.Rows[0]);
        Assert.False(sheet.IsCut);
    }

    [Theory]
    [InlineData("a,b,c\n1,2,3")]
    [InlineData("a\tb\tc\n1\t2\t3")]
    [InlineData("a|b|c\n1|2|3")]
    [InlineData("sep=;\na;b;c\n1;2;3")]
    public void The_separator_is_found(string text)
    {
        var sheet = CsvReader.Read(text, isCut: false);
        Assert.Equal(["a", "b", "c"], sheet.Header);
        Assert.Equal(["1", "2", "3"], Assert.Single(sheet.Rows));
    }

    [Fact]
    public void Quotes_hold_separators_line_breaks_and_quotes()
    {
        var sheet = CsvReader.Read("x,y\n\"a,b\",\"to\r\nlinjer og \"\"citat\"\"\"\n", isCut: false);
        Assert.Equal(["a,b", "to linjer og \"citat\""], Assert.Single(sheet.Rows));
    }

    [Fact]
    public void A_first_row_with_numbers_is_not_a_heading()
    {
        var sheet = CsvReader.Read("1;2\n3;4", isCut: false);
        Assert.Equal(["A", "B"], sheet.Header);
        Assert.Equal(2, sheet.Rows.Count);
    }

    [Fact]
    public void Rows_of_different_length_are_kept()
    {
        var sheet = CsvReader.Read("a;b\n1;2;3\n4\n", isCut: false);
        Assert.Equal(3, sheet.Header.Count);
        Assert.Equal(["4"], sheet.Rows[1]);
    }

    [Fact]
    public void Many_rows_and_columns_are_cut()
    {
        var wide = string.Join(';', Enumerable.Repeat("x", 500));
        var sheet = CsvReader.Read(string.Join('\n', Enumerable.Repeat(wide, 3000)), isCut: false);

        Assert.True(sheet.IsCut);
        Assert.Equal(CsvReader.MostRows, sheet.Rows.Count);
        Assert.Equal(CsvReader.MostColumns, sheet.Header.Count);
        Assert.All(sheet.Rows, row => Assert.True(row.Count <= CsvReader.MostColumns));
    }

    [Fact]
    public void The_half_line_at_the_end_of_a_cut_file_is_dropped()
    {
        var sheet = CsvReader.Read("a;b\n1;2\n3;4", isCut: true);
        Assert.Single(sheet.Rows);
        Assert.True(sheet.IsCut);
    }

    [Fact]
    public void A_quote_that_is_never_closed_does_not_hang()
    {
        var sheet = CsvReader.Read("a;b\n\"" + new string('x', 150_000) + "\n\n;;;", isCut: true);
        Assert.NotNull(sheet);
        Assert.Empty(CsvReader.Read("", isCut: false).Rows);
    }

    [Theory]
    [InlineData(0, "A")]
    [InlineData(25, "Z")]
    [InlineData(26, "AA")]
    [InlineData(701, "ZZ")]
    [InlineData(702, "AAA")]
    public void Columns_are_named_as_in_excel(int index, string expected) => Assert.Equal(expected, ColumnNames.Of(index));
}
