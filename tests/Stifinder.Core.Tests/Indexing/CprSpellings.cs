namespace Stifinder.Core.Tests.Indexing;

/// <summary>
/// The invented number 010203-1234 in every spelling the program has to know. One list, so that what is stored and
/// what is sent to Claude are held to the same.
/// </summary>
public static class CprSpellings
{
    public static TheoryData<string> Always { get; } =
    [
        "0102031234",
        "010203-1234",
        "010203 1234",
        "010203 - 1234",
        "010203- 1234",
        "010203 -1234",
        "010203   -   1234",
        "010203\u20101234", // hyphen
        "010203\u20111234", // non-breaking hyphen
        "010203\u20121234", // figure dash
        "010203\u20131234", // en dash
        "010203\u20141234", // em dash
        "010203\u20151234", // horizontal bar
        "010203\u22121234", // minus
        "010203\u00AD1234", // soft hyphen, which many PDFs use for a hyphen
        "010203\u20431234", // hyphen bullet
        "010203\uFE631234", // small hyphen
        "010203\uFF0D1234", // full-width hyphen
        "010203\u00A0-\u00A01234", // non-breaking spaces
        "010203\u202F\u2013\u202F1234", // narrow spaces around an en dash
        "010203\u00A01234",
        "010203\u200B-\u200B1234", // zero-width spaces
        "0102\u200B031234",
        "0102\u00AD03-1234",
        "010203\u00021234", // a control character, seen when a font has no name for its hyphen
        "010203\uFFFD1234", // unknown character
        "010203--1234", // en dash in LaTeX
        "010203\\-1234",
        "010203-\n1234",
        "010203-\r\n1234",
        "010203\n-1234",
        "010203\n1234",
        "010203\r\n\r\n1234",
        "010203\t1234",
        "010203 / 1234",
        "010203.1234",
        "010203_1234",
        "0 1 0 2 0 3 - 1 2 3 4",
        "0 1 0 2 0 3 1 2 3 4",
        "0  1  0  2  0  3  -  1  2  3  4",
        "0\u00A01\u00A00\u00A02\u00A00\u00A03\u00A0-\u00A01\u00A02\u00A03\u00A04",
        "0\n1\n0\n2\n0\n3\n1\n2\n3\n4", // a form with one box for each digit
        "0\t1\t0\t2\t0\t3\t1\t2\t3\t4",
        "01 02 03-1234",
        "01 02 03 - 1234",
        "01 02 03 1234",
        "01 02 03 12 34",
        "0102 03-1234",
        "01 0203-1234",
        "010 203-1234",
        "010203-12 34",
        "010203-1 234",
        "0 10203-1234",
        "01020 3-1234",
        "010203 12 34",
        "01.02.03-1234",
        "01/02/03-1234",
        "01-02-03-1234",
        "01.02.03 - 1234",
        "O10203-1234", // text recognition reads 0 as O and 1 as l
        "0l0203-l234",
        "\uFF10\uFF11\uFF10\uFF12\uFF10\uFF13-\uFF11\uFF12\uFF13\uFF14", // full-width digits
        "010203\u202A-\u202C1234", // marks for the reading direction
        "01\u20610203-1234",
        "01_02_03_1234", // file names often have _ for a space
        "01_02_03-1234",
        "01-02-2003-1234", // the year with its century
        "01.02.2003-1234",
        "01/02/2003-1234",
        "01 02 2003-1234",
        "01022003-1234",
        "01-02-20031234",
        "010220031234",
        "01-02-2003\u20111234",
    ];

    /// <summary>These can just as well be a date and an amount or a time, so they are kept in the index and only hidden from Claude.</summary>
    public static TheoryData<string> WhenSent { get; } =
    [
        "01.02.03 1234",
        "01-02-03 1234",
        "01-02-03\u00A01234",
        "01.02.03.1234",
        "01-02-03\n1234",
        "01-02-2003 1234",
        "01 02 2003 1234",
        "01_02_2003_1234",
        "01.02.2003.1234",
        "01-02-2003 - 1234",
        "01022003 1234",
        "01022003\n1234",
        "0102\u00AD03\u00AD1234",
        "010203\u00AD\u00AD\u00AD\u00AD\u00AD\u00AD\u00AD\u00AD\u00AD\u00AD\u00AD\u00AD\u00AD1234", // more than any gap can be, and nothing to see
    ];
}
