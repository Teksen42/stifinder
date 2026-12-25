using System.Globalization;
using System.Text.RegularExpressions;
using Stifinder.Core.Model;
using Stifinder.Core.Text;

namespace Stifinder.Core.Search;

/// <summary>What was read about size, and the text with those words replaced by <see cref="QueryText.Barrier"/>.</summary>
internal sealed record SizeReading(string Text, long? Min, long? Max, SortOrder Sort);

/// <summary>
/// Finds size in a normalized question: "over 1 GB", "mellem 10 og 50 mb", "den største", "hvad fylder mest", "små pdf'er".
/// A number needs a word that compares, because "abonnement 10 gb" and "iphone 128 gb" are names of things.
/// </summary>
internal static partial class SizeWords
{
    /// <summary>"Filer på 4 GB" is rarely exact, so a quarter to each side is let in.</summary>
    private const double About = 0.25;

    private const string Amount =
        @"(?:\d{1,6}(?:[.,]\d{1,3})?|en halv|et halvt|half an?|halvanden|halvandet|en|et|an?|one|to|two|tre|three|fire|four|fem|five|ti|ten|tyve|twenty|halvtreds|fifty|hundrede|et hundrede|a hundred)";

    private const string Unit = "(?:kilobytes?|kb|megabytes?|megs?|mega|mb|gigabytes?|gigs?|giga|gb|terabytes?|tera|tb|bytes?)";

    private const string Lead = "(?:(?:der|som|that|which) )?(?:(?:fylder|fylde|vejer|er|are|is|takes? up|taking up) )?(?:(?:paa|of) )?";
    private const string NumberWord = @"(?:(?:top )?(?:\d{1,3}|to|tre|fire|fem|seks|syv|otte|ni|ti|tyve|two|three|four|five|six|seven|eight|nine|ten|twenty) )?";
    private const string How = "(?:(?:saa|for|rigtig|virkelig|alt|al|all|so|the|af|of|min|mit|mine|my) )*";
    private const string Space = "(?:plads|pladsen|diskplads|lagerplads|lager|lageret|hukommelse|hukommelsen|space|disk space|storage|memory|room)";
    private const string Machine =
        "(?:computer|computeren|pc|pcen|maskine|maskinen|baerbar|baerbare|laptop|harddisk|harddisken|harddrev|disk|disken|drev|drevet|hard drive|hard disk|drive|mac|c drev|c drevet)";

    private const string End = @"(?![\w-])";

    private static readonly Dictionary<string, double> Numbers = new(StringComparer.Ordinal)
    {
        ["en halv"] = 0.5,
        ["et halvt"] = 0.5,
        ["half a"] = 0.5,
        ["half an"] = 0.5,
        ["halvanden"] = 1.5,
        ["halvandet"] = 1.5,
        ["en"] = 1,
        ["et"] = 1,
        ["a"] = 1,
        ["an"] = 1,
        ["one"] = 1,
        ["to"] = 2,
        ["two"] = 2,
        ["tre"] = 3,
        ["three"] = 3,
        ["fire"] = 4,
        ["four"] = 4,
        ["fem"] = 5,
        ["five"] = 5,
        ["ti"] = 10,
        ["ten"] = 10,
        ["tyve"] = 20,
        ["twenty"] = 20,
        ["halvtreds"] = 50,
        ["fifty"] = 50,
        ["hundrede"] = 100,
        ["et hundrede"] = 100,
        ["a hundred"] = 100,
    };

    public static SizeReading Read(string text)
    {
        if (!Any().IsMatch(text))
        {
            return new SizeReading(text, null, null, SortOrder.Relevance);
        }

        long? min = null;
        long? max = null;
        var sort = SortOrder.Relevance;
        Take(Between(), match =>
        {
            var last = Bytes(match.Groups["b"].Value, match.Groups["v"].Value);
            var first = Bytes(match.Groups["a"].Value, match.Groups["u"].Success ? match.Groups["u"].Value : match.Groups["v"].Value);
            (min, max) = first <= last ? (first, last) : (last, first);
        });
        Take(AtLeast(), match => min = Bytes(match.Groups["a"].Value, match.Groups["u"].Value));
        Take(AtMost(), match => max = Bytes(match.Groups["a"].Value, match.Groups["u"].Value));
        Take(Roughly(), match =>
        {
            var size = Bytes(match.Groups["a"].Value, match.Groups["u"].Value);
            min = size == 0 ? min : (long)(size * (1 - About));
            max = (long)(size * (1 + About));
        });
        Take(Empty(), match =>
        {
            if (IsKind(match.Groups["w"].Value))
            {
                max = 0;
            }
        }, match => IsKind(match.Groups["w"].Value) ? match.Groups["a"].Length : 0);
        Take(Largest(), _ => Order(SortOrder.Largest));
        if (FreeSpace().IsMatch(text) && IsAllFiller(Cleaning().Replace(FreeSpace().Replace(WithoutEverywhere(text), " "), " ")))
        {
            // "Hvad kan jeg slette for at få plads", but "få plads i børnehaven" is about a kindergarten.
            text = Cleaning().Replace(FreeSpace().Replace(text, match => QueryText.Blank(match.Length)), match => QueryText.Blank(match.Length));
            Order(SortOrder.Largest);
        }

        Take(Smallest(), _ => Order(SortOrder.Smallest));
        Take(HowLarge(), match =>
        {
            if (match.Groups["w"].Success)
            {
                Order(SortOrder.Largest); // "hvor store er mine videoer"
            }
        }, match => match.Groups["a"].Length);
        Take(Large(), _ => Order(SortOrder.Largest), match => IsKind(match.Groups["w"].Value) ? match.Groups["a"].Length : 0);
        Take(Small(), _ => Order(SortOrder.Smallest), match => IsKind(match.Groups["w"].Value) ? match.Groups["a"].Length : 0);
        if (min is not null || max is not null || sort != SortOrder.Relevance)
        {
            Take(SizeItself(), _ => { });
        }

        return new SizeReading(text, min, max, sort);

        void Order(SortOrder order) => sort = sort == SortOrder.Relevance ? order : sort;

        // Only as much as "length" says is blanked out. 0 means that it was something else after all.
        void Take(Regex pattern, Action<Match> read, Func<Match, int>? length = null) =>
            text = pattern.Replace(text, match =>
            {
                var used = length is null ? match.Length : length(match);
                if (used == 0)
                {
                    return match.Value;
                }

                read(match);
                return string.Concat(QueryText.Blank(used), match.Value.AsSpan(used));
            });
    }

    /// <summary>"På min computer" is everywhere, and no word to look for. But a "kvittering på min computer" is for the computer.</summary>
    public static string WithoutEverywhere(string text) => Everywhere().Replace(text, match => QueryText.Blank(match.Length));

    /// <summary>"Store videoer" is about size, but "den store rapport" is about a report.</summary>
    private static bool IsKind(string word)
    {
        var apostrophe = word.IndexOfAny(['\'', '’', '´', '`']);
        word = apostrophe > 0 ? word[..apostrophe] : word;
        return KindWords.IsFileWord(word) || KindWords.Find(word) is not null;
    }

    private static bool IsAllFiller(string text) => TextNormalizer.Words(text).All(FillerWords.Contains);

    private static long Bytes(string amount, string unit)
    {
        var number = Numbers.TryGetValue(amount, out var known) ? known : double.Parse(amount.Replace(',', '.'), CultureInfo.InvariantCulture);
        var power = unit[0] switch { 'k' => 1, 'm' => 2, 'g' => 3, 't' => 4, _ => 0 };
        return (long)(number * Math.Pow(1024, power));
    }

    /// <summary>A quick look, so the many questions that have nothing to do with size cost nothing.</summary>
    [GeneratedRegex("byte|[kmgt]b|gig|meg|stoer|stor|tung|fyld|plads|mindst|smaa|lille|tom|empty|size|big|larg|huge|heav|small|space|storage|kaempe|enorm|disk|drev|drive|full", RegexOptions.CultureInvariant)]
    private static partial Regex Any();

    [GeneratedRegex(@"\b" + Lead + "(?:mellem|between|fra|from) (?<a>" + Amount + ") ?(?<u>" + Unit + ")? (?:og|and|til|to) (?<b>" + Amount + ") ?(?<v>" + Unit + ")" + End, RegexOptions.CultureInvariant)]
    private static partial Regex Between();

    [GeneratedRegex(@"\b" + Lead + "(?:over|mere end|stoerre end|tungere end|mindst|minimum|min|fra|bigger than|larger than|greater than|heavier than|more than|at least|above) (?<a>" + Amount + ") ?(?<u>" + Unit + ")" + End, RegexOptions.CultureInvariant)]
    private static partial Regex AtLeast();

    [GeneratedRegex(@"\b" + Lead + "(?:under|mindre end|hoejst|maksimalt|maksimum|maks|maximum|max|op til|smaller than|less than|below|at most|up to) (?<a>" + Amount + ") ?(?<u>" + Unit + ")" + End, RegexOptions.CultureInvariant)]
    private static partial Regex AtMost();

    [GeneratedRegex(@"(?:\b(?:der fylder|som fylder|fylder|fil paa|filer paa|filen paa|files? of|paa|omkring|cirka|ca\.?|about|around|roughly) )+(?<a>" + Amount + ") ?(?<u>" + Unit + ")" + End, RegexOptions.CultureInvariant)]
    private static partial Regex Roughly();

    [GeneratedRegex(@"\b(?<a>(?:helt )?(?:tomme|tomt|tom|empty|blank|zero byte)) (?<w>[\w'’´`]+)", RegexOptions.CultureInvariant)]
    private static partial Regex Empty();

    [GeneratedRegex(
        @"\b(?:" + NumberWord + "(?:allerstoerste|stoerste|tungeste|largest|biggest|heaviest)" +
        "|(?:er |is |are )(?:allerstoerst|stoerst|tungest)" +
        "|(?:(?:der|som|that|which) )?(?:er|is|are) (?:alt )?(?:for|too) (?:stort?|store|tunge?|big|large|heavy)" +
        "|pladskraevende|pladsslugere?|pladsroevere?|space hogs?" +
        "|(?:sorter|sorteret|sortere|sort|sorted|order|ordered|ordnet) (?:efter|by) (?:stoerrelse|size)|(?:efter|by) (?:stoerrelse|size)" +
        "|(?:(?:der|som|that|which) )?(?:aeder|sluger|spiser|eating|hogging|filling|using)(?: op| up)? (?:hele )?(?:min |mit |my |the )" + Machine +
        "|(?:(?:der|som) )?(?:fylder|fylde) " + How + "(?:allermest|mest|meget)(?: (?:af )?(?:min )?" + Space + ")?" +
        "|(?:(?:der|som|that|which) )?(?:optager|tager|bruger|sluger|aeder|spiser|takes?|taking|uses?|using|eats?|eating|hogs?|hogging|fills?|filling)(?: up| op)? " + How + "(?:(?:allermest|mest|meget|alle|most|much) )?" + How + Space +
        "|(?:mest|most) " + Space +
        "|(?:min |mit |my )?" + Machine + " (?:er|is) (?:naesten |ved at vaere |helt |almost |nearly )?(?:fuldt|fuld|fyldt|full)" +
        ")" + End, RegexOptions.CultureInvariant)]
    private static partial Regex Largest();

    [GeneratedRegex(@"\b(?:(?:faa|frigoere?|frigive|skaffe|skabe|mangler|mangle|have|har|free|clear|need|make|get|more|mere|nok|enough|toer for|out of|low on|short on) )+(?:up )?(?:(?:some|more|mere|lidt|noget|nok|ikke|enough|af) )*" + Space + End, RegexOptions.CultureInvariant)]
    private static partial Regex FreeSpace();

    /// <summary>What people do when there is no more space.</summary>
    [GeneratedRegex(@"\b(?:slettes?|rydd?e?|rense|fjerne|smide|loebet|delete|remove|clean|running|run)\b", RegexOptions.CultureInvariant)]
    private static partial Regex Cleaning();

    /// <summary>Left over in "hvad fylder den største zip", where the size has been understood.</summary>
    [GeneratedRegex(@"\b(?:fylder|fylde|vejer|stoerrelse|stoerrelsen|size|sizes)\b", RegexOptions.CultureInvariant)]
    private static partial Regex SizeItself();

    [GeneratedRegex(
        @"\b(?:" + NumberWord + "(?:allermindste|mindste|letteste|smallest|tiniest)" +
        "|(?:er |is |are )(?:allermindst|mindst|lettest)" +
        "|(?:(?:der|som) )?(?:fylder|fylde) (?:allermindst|mindst|lidt)(?: " + Space + ")?|(?:mindst|least) " + Space + ")" + End, RegexOptions.CultureInvariant)]
    private static partial Regex Smallest();

    [GeneratedRegex(@"\b(?<a>(?:hvor|how) (?:stort?|store|tunge?|meget plads|meget|big|large|heavy|much space|much) (?:fylder|optager|er|bruger|tager|is|are|do|does)(?: egentlig)?) (?:(?:min|mine|mit|den|det|de|alle|my|the|all) )*(?<w>(?:videoer|billeder|pdf|filer|videos|pictures|files|photos)\w*)?", RegexOptions.CultureInvariant)]
    private static partial Regex HowLarge();

    [GeneratedRegex(@"\b(?<a>(?:meget |rigtig |really |very )?(?:stort?|store|tunge?|tungt|kaempe|kaempestore|enorme?|big|large|huge|heavy)) (?<w>[\w'’´`]+)", RegexOptions.CultureInvariant)]
    private static partial Regex Large();

    [GeneratedRegex(@"\b(?<a>(?:meget |helt |rigtig |really |very )?(?:smaa|lille|lidet|bittesmaa|small|tiny|little)) (?<w>[\w'’´`]+)", RegexOptions.CultureInvariant)]
    private static partial Regex Small();

    [GeneratedRegex(@"\b(?:(?:paa|i|on|in) )(?:(?:hele|min|mit|denne|den|my|the|this|entire|whole) )*" + Machine + End, RegexOptions.CultureInvariant)]
    private static partial Regex Everywhere();
}
