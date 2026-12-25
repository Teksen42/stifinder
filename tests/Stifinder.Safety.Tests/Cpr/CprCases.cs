namespace Stifinder.Safety.Tests.Cpr;

/// <summary>One way a number can stand in a text. The text is <c>Before + Number + After</c>.</summary>
public sealed record CprCase(string Before, string Number, string After)
{
    public string Text => Before + Number + After;
}

/// <summary>
/// All numbers are invented: a seventh digit of 0-3 with the years 00-10 means born 1900-1910, so nobody alive has them,
/// and the two others are born in 2036. None are checked with modulus 11, because real numbers since 2007 fail it too.
/// </summary>
public static class CprCases
{
    private const char Dash = '-';

    /// <summary>Ways a number is written that must be masked, by name.</summary>
    public static IReadOnlyDictionary<string, CprCase> Masked { get; } = new Dictionary<string, CprCase>(StringComparer.Ordinal)
    {
        // The dash and what people, programs and fonts use instead of it.
        ["med bindestreg"] = new("Mit nummer er ", "010203-1234", " og jeg bor her"),
        ["uden bindestreg"] = new("Mit nummer er ", "0102031234", " og jeg bor her"),
        ["mellemrum i stedet for bindestreg"] = new("nr ", "010203 1234", " ok"),
        ["to mellemrum"] = new("nr ", "010203  1234", " ok"),
        ["tankestreg"] = new("nr ", "010203\u20131234", " ok"),
        ["lang tankestreg"] = new("nr ", "010203\u20141234", " ok"),
        ["hård bindestreg"] = new("nr ", "010203\u20111234", " ok"),
        ["typografisk bindestreg"] = new("nr ", "010203\u20101234", " ok"),
        ["talstreg"] = new("nr ", "010203\u20121234", " ok"),
        ["minustegn"] = new("nr ", "010203\u22121234", " ok"),
        ["blød bindestreg"] = new("nr ", "010203\u00AD1234", " ok"),
        ["blød bindestreg efter bindestreg"] = new("nr ", "010203-\u00AD1234", " ok"),
        ["bred bindestreg"] = new("nr ", "010203\uFF0D1234", " ok"),
        ["lille bindestreg"] = new("nr ", "010203\uFE631234", " ok"),
        ["et tegn ingen kunne læse"] = new("nr ", "010203\uFFFD1234", " ok"),

        // Space around the dash.
        ["mellemrum om bindestregen"] = new("nr ", "010203 - 1234", " ok"),
        ["mellemrum om tankestregen"] = new("nr ", "010203 \u2013 1234", " ok"),
        ["mellemrum før bindestregen"] = new("nr ", "010203 -1234", " ok"),
        ["mellemrum efter bindestregen"] = new("nr ", "010203- 1234", " ok"),
        ["hårdt mellemrum"] = new("nr ", "010203\u00A01234", " ok"),
        ["hårde mellemrum om bindestregen"] = new("nr ", "010203\u00A0-\u00A01234", " ok"),
        ["tyndt mellemrum"] = new("nr ", "010203\u20091234", " ok"),
        ["smalt hårdt mellemrum"] = new("nr ", "010203\u202F1234", " ok"),
        ["tynde mellemrum mellem delene"] = new("nr ", "01\u200902\u200903\u20091234", " ok"),
        ["usynligt tegn før bindestregen"] = new("nr ", "010203\u200B-1234", " ok"),
        ["usynligt tegn efter bindestregen"] = new("nr ", "010203-\u20601234", " ok"),
        ["retningsmærke midt i"] = new("nr ", "010203\u200E-1234", " ok"),

        // Line breaks.
        ["linjeskift efter bindestregen"] = new("nr ", "010203-\n1234", " ok"),
        ["windows-linjeskift efter bindestregen"] = new("nr ", "010203-\r\n1234", " ok"),
        ["linjeskift før bindestregen"] = new("nr ", "010203\n-1234", " ok"),
        ["linjeskift i stedet for bindestreg"] = new("nr ", "010203\n1234", " ok"),
        ["linjeskift og indrykning"] = new("nr ", "010203-\n  1234", " ok"),

        // Digits pulled apart by a PDF or by text recognition.
        ["hvert ciffer for sig"] = new("nr ", "0 1 0 2 0 3 - 1 2 3 4", " ok"),
        ["hvert ciffer for sig uden streg"] = new("nr ", "0 1 0 2 0 3 1 2 3 4", " ok"),
        ["dag, måned og år for sig"] = new("nr ", "01 02 03-1234", " ok"),
        ["dag, måned og år for sig uden streg"] = new("nr ", "01 02 03 1234", " ok"),
        ["dag og måned for sig"] = new("nr ", "0102 03-1234", " ok"),
        ["løbenummer delt i to"] = new("nr ", "010203-12 34", " ok"),
        ["løbenummer delt i cifre"] = new("nr ", "010203 - 1 2 3 4", " ok"),
        ["første ciffer revet af"] = new("nr ", "0 10203-1234", " ok"),
        ["punktummer i datoen"] = new("nr ", "01.02.03-1234", " ok"),
        ["skråstreger i datoen"] = new("nr ", "01/02/03-1234", " ok"),

        // Right up against other characters.
        ["alene i teksten"] = new("", "010203-1234", ""),
        ["alene på en linje"] = new("før\n", "0102031234", "\nefter"),
        ["efter CPR kolon"] = new("CPR: ", "010203-1234", ""),
        ["efter cpr.nr."] = new("cpr.nr.", "010203-1234", " Navn"),
        ["efter CPR-nummer uden mellemrum"] = new("CPR-nummer:", "0102031234", ";"),
        ["klistret på bogstaverne før"] = new("CPR", "010203-1234", " Navn"),
        ["klistret på bogstaver på begge sider"] = new("Personnummer", "0102031234", "Navn"),
        ["punktum efter"] = new("Nummeret er ", "010203-1234", "."),
        ["komma efter"] = new("Hans, ", "010203-1234", ", Aalborg"),
        ["i parentes"] = new("Hans (", "010203-1234", ")"),
        ["i anførselstegn"] = new("skriv \"", "010203-1234", "\" her"),
        ["understreger som i et filnavn"] = new("scan_", "0102031234", "_side2.pdf"),
        ["bindestreger om nummeret"] = new("lønseddel-", "010203-1234", "-maj"),
        ["efter et lille tal"] = new("Bilag 5 ", "010203-1234", " side 2"),
        ["før et beløb"] = new("", "010203-1234", " 500 kr."),

        // In other formats.
        ["i en mailadresse"] = new("skriv til ", "010203-1234", "@eksempel.dk i dag"),
        ["i en mailadresse uden streg"] = new("mailto:", "0102031234", "@eksempel.dk"),
        ["i en netadresse"] = new("https://eksempel.dk/borger?cpr=", "010203-1234", "&side=2"),
        ["i stien i en netadresse"] = new("https://eksempel.dk/borger/", "0102031234", "/journal"),
        ["som tekst i json"] = new("{\"cpr\":\"", "010203-1234", "\",\"navn\":\"Hans\"}"),
        ["som tal i json"] = new("{\"cpr\":", "1102031234", ",\"alder\":7}"),
        ["i en csv-celle"] = new("Hans;", "010203-1234", ";Aalborg"),
        ["i en csv-celle med anførselstegn"] = new("\"Hans\",\"", "0102031234", "\",\"Aalborg\""),
        ["i csv efter et tal"] = new("17;", "0102031234", ";42"),
        ["mellem xml-mærker"] = new("<cpr>", "010203-1234", "</cpr>"),
        ["i en tabel med tabulatorer"] = new("Hans\t", "0102031234", "\tAalborg"),

        // Other digits and other numbers that are also CPR numbers.
        ["brede cifre"] = new("nr ", "\uFF10\uFF11\uFF10\uFF12\uFF10\uFF13\uFF0D\uFF11\uFF12\uFF13\uFF14", " ok"),
        ["arabiske cifre"] = new("nr ", "\u0660\u0661\u0660\u0662\u0660\u0663-\u0661\u0662\u0663\u0664", " ok"),
        ["persiske cifre"] = new("nr ", "\u06F0\u06F1\u06F0\u06F2\u06F0\u06F3-\u06F1\u06F2\u06F3\u06F4", " ok"),
        ["arabiske cifre uden streg"] = new("nr ", "\u0660\u0661\u0660\u0662\u0660\u0663\u0661\u0662\u0663\u0664", " ok"),
        ["erstatningsnummer med dag plus 60"] = new("nr ", "610203-1234", " ok"),
        ["erstatningsnummer uden streg"] = new("nr ", "9112031234", " ok"),
        ["sidste dag i måneden"] = new("nr ", "311209-1234", " ok"),
        ["skuddag"] = new("nr ", "290204-1234", " ok"),
        ["født efter 2000"] = new("nr ", "240236-4567", " ok"),
        ["født efter 2000 uden streg"] = new("nr ", "2402365678", " ok"),
        ["løbenummer med nuller"] = new("nr ", "010203-0001", " ok"),
    };

    /// <summary>Texts that look a little like it and must come through unchanged.</summary>
    public static IReadOnlyDictionary<string, string> Untouched { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        // Phone numbers. The digits are chosen so they begin with a valid day and month.
        ["telefon i par"] = "Ring 20 10 11 12 i morgen",
        ["telefon ud i et"] = "Ring 20101112 i morgen",
        ["telefon to gange fire"] = "Ring 2010 1112 i morgen",
        ["telefon med landekode"] = "Ring +45 20 10 11 12 i morgen",
        ["telefon med landekode ud i et"] = "Ring +4520101112 i morgen",
        ["telefon med landekode og et mellemrum"] = "Ring +45 20101112 i morgen",
        ["telefon med 0045"] = "Ring 0045 20101112 i morgen",
        ["telefon med bindestreger"] = "Ring (+45) 20-10-11-12 i morgen",
        ["to telefonnumre med komma"] = "20 10 11 12, 30 11 10 40",
        ["to telefonnumre med skråstreg"] = "20101112/30111040",
        ["to telefonnumre på hver sin linje"] = "20 10 11 12\n30 11 10 40",
        ["telefon og et årstal"] = "20 10 11 12 (siden 2019)",

        // Dates and times.
        ["iso-dato"] = "2026-12-24",
        ["dansk dato"] = "24-12-2026",
        ["dansk dato med punktummer"] = "24.12.2026",
        ["dansk dato med kort år"] = "24-12-26",
        ["dato og klokkeslæt"] = "24-12-26 10:30",
        ["lang dato og klokkeslæt"] = "24-12-2026 10:30",
        ["iso-dato og klokkeslæt"] = "2026-12-24T10:30:15",
        ["tidsstempel ud i et"] = "20261224103015",
        ["tidsstempel i et billednavn"] = "IMG_20261224_103015.jpg",
        ["dato og klokkeslæt i et filnavn"] = "log-20261224-1030.txt",
        ["to datoer efter hinanden"] = "24.12.2026-31.12.2026",
        ["periode med korte år"] = "24.12.26-28.12.26",
        ["sekunder siden 1970 i tusindedele"] = "1712345678901",
        ["seks cifre alene"] = "Uge 51, 241226",

        // Money and other amounts.
        ["beløb med punktummer"] = "1.012.345.678 kr.",
        ["beløb med mellemrum"] = "1 012 345 678 kr.",
        ["beløb med ører"] = "Pris: 101.234,50 kr.",
        ["stort beløb med ører"] = "12.101.234,50 kr.",
        ["koordinater"] = "55.676098, 12.568337",

        // Numbers of things.
        ["cvr-nummer"] = "CVR-nr. 10 11 20 30",
        ["cvr-nummer ud i et"] = "CVR 10112030",
        ["produktionsenhed"] = "P-nr. 1027345678",
        ["iban ud i et"] = "DK5000400440116243",
        ["iban i firere"] = "DK12 3401 0203 1234 56",
        ["konto hvor de sidste ti ikke er en dato"] = "Reg. 5301 konto 4500123456",
        ["ordrenummer med otte cifre"] = "Ordre 10112030",
        ["ordrenummer med ni cifre"] = "Ordre 101120301",
        ["ordrenummer med elleve cifre"] = "Ordre 10112030123",
        ["ordrenummer med seks og tre"] = "Ordre 101120-123",
        ["ordrenummer med fire og fire"] = "Ordre 1011-2030",
        ["varenummer med stregkode"] = "5701012034567",
        ["isbn"] = "978-87-02-12345-6",
        ["ti cifre med dag 45"] = "Sag 4512201234",
        ["ti cifre med dag 0"] = "Sag 0012201234",
        ["ti cifre med måned 0"] = "Sag 1000201234",
        ["version"] = "Windows 10.0.19041.1234",
        ["netværksadresse"] = "10.11.12.13:8080",
        ["guid"] = "3f2504e0-4f89-11d3-9a0c-0305e82c3301",
        ["cifre med bogstaver imellem"] = "a010203b1234",
    };

    /// <summary>
    /// Ways where a masker has to choose between missing a number and hiding something harmless, or that take more than
    /// a look at the text. The tests say which of them are handled, but only as information.
    /// </summary>
    public static IReadOnlyDictionary<string, CprCase> Debatable { get; } = new Dictionary<string, CprCase>(StringComparer.Ordinal)
    {
        ["fuldt årstal"] = new("nr ", "01021903-1234", " ok"),
        ["fuldt årstal med bindestreger"] = new("nr ", "01-02-1903-1234", " ok"),
        ["tabulator i stedet for bindestreg"] = new("Hans\t", "010203\t1234", "\tAalborg"),
        ["to csv-kolonner"] = new("Hans;", "010203;1234", ";Aalborg"),
        ["bindestreg som i en netadresse"] = new("cpr=", "010203%2D1234", "&x"),
        ["bindestreg som i json"] = new("{\"cpr\":\"", "010203\\u002D1234", "\"}"),
        ["O i stedet for nul"] = new("CPR ", "O1O2O3-1234", " ok"),
        ["første nul tabt i et regneark"] = new("CPR ", "102031234", " ok"),
        ["fede cifre fra matematik"] = new("nr ", "\U0001D7CE\U0001D7CF\U0001D7CE\U0001D7D0\U0001D7CE\U0001D7D1-\U0001D7CF\U0001D7D0\U0001D7D1\U0001D7D2", " ok"),
        ["erstatningsnummer med bogstaver"] = new("nr ", "010203-1AB4", " ok"),
        ["skråstreg i stedet for bindestreg"] = new("nr ", "010203/1234", " ok"),
        ["bindestreger i datoen"] = new("nr ", "01-02-03-1234", " ok"),
        ["par som et fransk telefonnummer"] = new("nr ", "01 02 03 12 34", " ok"),
    };

    /// <summary>
    /// Not CPR numbers, but so close that the real masker hides them too. That is the right way to be wrong: such a number
    /// cannot be searched for, and nothing leaks. The test only says that no digit of the text around them is touched.
    /// </summary>
    public static IReadOnlyDictionary<string, CprCase> HiddenToBeSafe { get; } = new Dictionary<string, CprCase>(StringComparer.Ordinal)
    {
        ["ordrenummer med seks og fem"] = new("Ordre ", "101120-1234", "5"),
        ["ti cifre med måned 13"] = new("Sag ", "101320-1234", ""),
        ["ti cifre med dag 95"] = new("Sag ", "951220-1234", ""),
        ["tal i en regneopgave"] = new("", "101120 + 1234", " = 102354"),
    };

    public static TheoryData<string> HiddenToBeSafeNames => [.. HiddenToBeSafe.Keys];

    public static TheoryData<string> MaskedNames => [.. Masked.Keys];

    public static TheoryData<string> UntouchedNames => [.. Untouched.Keys];

    public static TheoryData<string> DebatableNames => [.. Debatable.Keys];

    /// <summary>The digits of a text as 0-9, whatever alphabet they are written in.</summary>
    public static string Digits(string text) =>
        string.Concat(text.EnumerateRunes().Where(System.Text.Rune.IsDigit).Select(digit => (char)('0' + (int)System.Text.Rune.GetNumericValue(digit))));

    /// <summary>The number the way it could be found again in raw bytes: with the dash and without.</summary>
    public static IEnumerable<string> Spellings(string number)
    {
        var digits = Digits(number);
        return [digits, digits[..6] + Dash + digits[6..]];
    }
}
