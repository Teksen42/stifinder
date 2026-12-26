using System.Globalization;
using System.Text.RegularExpressions;
using Stifinder.Core.Model;

namespace Stifinder.Core.Search;

/// <summary>A stretch of local time, first day included and last day not.</summary>
internal readonly record struct Period(DateTime? From, DateTime? To);

/// <summary>What was read about time, and the text with those words replaced by <see cref="QueryText.Barrier"/>.</summary>
/// <param name="Names">What the time is called in the names of files and folders, when it was a season or a holiday.</param>
internal sealed record TimeReading(string Text, Period Period, SortOrder Sort, IReadOnlyList<string> Names);

/// <summary>
/// Finds time in a normalized question: "i går", "fra november", "for 3 dage siden", "før jul", "nyeste".
/// A date without a year is the latest one that has begun, because files are from the past.
/// </summary>
internal static partial class TimeWords
{
    private const string Month = "januar|january|februar|february|marts|march|april|maj|may|juni|june|juli|july|august|september|oktober|october|november|december";
    private const string ShortMonth = "jan|feb|mar|apr|jun|jul|aug|sept|sep|okt|oct|nov|dec";
    private const string Weekday = "mandag|tirsdag|onsdag|torsdag|fredag|loerdag|soendag|monday|tuesday|wednesday|thursday|friday|saturday|sunday";
    private const string HolidayDay = "christmas eve|christmas day|boxing day|new year['’]?s eve|new year['’]?s day";
    private const string Season = HolidayDay + "|jul|julen|juleferien|juleferie|christmas|nytaar|new year|paaske|paasken|paaskeferien|paaskeferie|easter|sommer|sommeren|sommerferien|sommerferie|sommers|summer|foraar|foraaret|foraars|spring|" +
        "efteraar|efteraaret|efteraarsferien|efteraarsferie|efteraars|autumn|vinter|vinteren|vinterferien|vinterferie|vinters|winter";
    private const string Number = @"\d{1,4}|en|et|to|tre|fire|fem|seks|syv|otte|ni|ti|elleve|tolv|fjorten|tyve|tredive|a|one|two|three|four|five|six|seven|eight|nine|ten|et par|par|nogle faa|a couple of|a few|few";
    private const string Unit = "dage|dag|dages|days|day|uger|uge|ugers|weeks|week|maaneder|maaned|maaneders|months|month|aars|aar|years|year";

    private const string Day =
        @"20\d\d-\d{1,2}-\d{1,2}" +
        @"|\d{1,2}[./-]\d{1,2}[./-](?:20)?\d\d" +
        @"|\d{1,2}/\d{1,2}" +
        @"|\d{1,2}(?:\.|st|nd|rd|th)? ?(?:of )?(?:" + Month + "|" + ShortMonth + @")\b(?:,? 20\d\d)?" +
        "|(?:" + Month + @") \d{1,2}(?:st|nd|rd|th)(?:,? 20\d\d)?";

    /// <summary>Points in time that are only read as time after a word such as "fra" or "før".</summary>
    private const string Absolute =
        "(?:(?:den|d\\.|the) )?(?:" + Day +
        "|(?:(?:starten|begyndelsen|midten|slutningen|slut|midt|start|beginning|middle|end) (?:af|i|of|in) )?(?:" + Month + @")(?: 20\d\d)?" +
        @"|(?:aaret |aar )?20\d\d" +
        "|(?:" + Weekday + ")s?" +
        "|(?:" + Season + @")(?: 20\d\d)?)";

    private const string PartOfDay = "(?:morges|formiddags|eftermiddags|aftes|aften|nat|morning|afternoon|evening|night)";

    /// <summary>Points in time that cannot mean anything else.</summary>
    private const string Relative =
        "(?:tidligere |earlier )?(?:i ?dag|today)|i morges|i formiddags|i eftermiddags|i ?gaar(?: " + PartOfDay + ")?|i gaars|i aftes|yesterday(?: " + PartOfDay + ")?|i ?forgaars" +
        "|(?:i )?(?:denne|dette|this|sidste|forrige|last|previous) (?:uge|week|maaned|month|aar|year|semester|weekend|" + Month + "|" + Season + ")(?:['’]?s)?" +
        "|i weekenden|(?:in |on )?the weekend|forleden(?: dag| uge)?|the other day" +
        "|i aar|i fjor" +
        "|(?:i|sidste|last|on) (?:" + Weekday + ")s?" +
        "|on (?:" + HolidayDay + @")(?: 20\d\d)?";

    /// <summary>How soon a month or a holiday must begin to be the one that is meant.</summary>
    private const int DaysAhead = 92;

    private const string Moment = "(?:" + Relative + "|" + Absolute + ")";
    private const string End = @"(?![\w-])";

    private static readonly string[][] MonthsByNumber =
    [
        ["januar", "january", "jan"], ["februar", "february", "feb"], ["marts", "march", "mar"], ["april", "apr"], ["maj", "may"], ["juni", "june", "jun"],
        ["juli", "july", "jul"], ["august", "aug"], ["september", "sept", "sep"], ["oktober", "october", "okt", "oct"], ["november", "nov"], ["december", "dec"],
    ];

    /// <summary>What the names of a season or a holiday begin with.</summary>
    private static readonly string[][] SeasonsInNames =
        [["sommer", "summer"], ["jul", "christmas", "xmas"], ["paaske", "easter"], ["efteraar", "autumn"], ["vinter", "winter"], ["foraar", "spring"], ["nytaar", "new year"]];

    private static readonly Dictionary<string, int> MonthNumbers = MonthsByNumber
        .SelectMany((names, at) => names.Select(name => (name, at)))
        .ToDictionary(month => month.name, month => month.at + 1, StringComparer.Ordinal);

    private static readonly Dictionary<string, int> Numbers = new(StringComparer.Ordinal)
    {
        ["en"] = 1,
        ["et"] = 1,
        ["a"] = 1,
        ["one"] = 1,
        ["to"] = 2,
        ["two"] = 2,
        ["par"] = 3,
        ["et par"] = 3,
        ["a couple of"] = 3,
        ["nogle faa"] = 4,
        ["a few"] = 4,
        ["few"] = 4,
        ["tre"] = 3,
        ["three"] = 3,
        ["fire"] = 4,
        ["four"] = 4,
        ["fem"] = 5,
        ["five"] = 5,
        ["seks"] = 6,
        ["six"] = 6,
        ["syv"] = 7,
        ["seven"] = 7,
        ["otte"] = 8,
        ["eight"] = 8,
        ["ni"] = 9,
        ["nine"] = 9,
        ["ti"] = 10,
        ["ten"] = 10,
        ["elleve"] = 11,
        ["tolv"] = 12,
        ["fjorten"] = 14,
        ["tyve"] = 20,
        ["tredive"] = 30,
    };

    public static TimeReading Read(string text, DateTime now)
    {
        var today = now.Date;
        DateTime? from = null;
        DateTime? to = null;
        var sort = SortOrder.Relevance;
        IReadOnlyList<string> names = [];

        Take(Between(), match =>
        {
            if (ReadMoment(match.Groups["a"].Value, today) is not { } first || ReadMoment(match.Groups["b"].Value, today) is not { } last)
            {
                return null;
            }

            // "fra november til januar" begins in the year before.
            var start = first.From > last.From ? first.From.AddYears(-1) : first.From;
            return new Period(start, last.To);
        });
        Take(OlderThan(), match => Back(today, match) is { } moment ? new Period(null, moment.Exact) : null);
        Take(Ago(), match => Back(today, match) is { } moment ? new Period(moment.From, moment.To) : null);
        Take(Latest(), match => Back(today, match) is { } moment ? new Period(moment.Exact, null) : null);
        Take(Boundary(), match => ReadMoment(match.Groups["a"].Value, today) is not { } moment
            ? null
            : match.Groups["p"].Value switch
            {
                "foer" or "inden" or "before" => new Period(null, moment.Before),
                "indtil" or "until" => new Period(null, moment.To),
                "siden" or "since" => new Period(moment.Before, null),
                _ => new Period(moment.After, null),
            });
        Order(Recently(), SortOrder.Newest);
        var hasHappened = PastTense().IsMatch(text);
        var isPlan = Plan().IsMatch(text);
        Take(In(), match => ReadMoment(match.Groups["a"].Value, today) is not { } moment || IsStillToCome(match, moment) ? null : new Period(moment.From, moment.To));

        Order(Newest(), SortOrder.Newest);
        Order(Oldest(), SortOrder.Oldest);
        Order(First(), SortOrder.Oldest);
        return new TimeReading(text, new Period(from, to), sort, names);

        // No file has been saved in a time that is still to come, so then the words are what the file is about. "I december"
        // means the coming one when it is close, but "fra december" and "hvad lavede jeg i december" are about the last one.
        bool IsStillToCome(Match match, Point moment)
        {
            if (moment.From > today)
            {
                return true;
            }

            var name = match.Groups["a"].Value;
            if (hasHappened || FromTime().IsMatch(match.Value) || YearInText().IsMatch(name) || ReadRelative(name))
            {
                return false;
            }

            return moment.From.AddYears(1) <= today.AddDays(DaysAhead) || (isPlan && moment.To > today);
        }

        void Take(Regex pattern, Func<Match, Period?> read) =>
            text = pattern.Replace(text, match =>
            {
                if (read(match) is not { } period)
                {
                    return match.Value;
                }

                names = names.Count == 0 ? SeasonNames(match.Value) : names;
                from = from is null || period.From > from ? period.From ?? from : from;
                to = to is null || period.To < to ? period.To ?? to : to;
                return QueryText.Blank(match.Length);
            });

        void Order(Regex pattern, SortOrder order)
        {
            text = pattern.Replace(text, match =>
            {
                sort = sort == SortOrder.Relevance ? order : sort;
                return QueryText.Blank(match.Length);
            });
        }
    }

    /// <summary>"I dag", "sidste jul" and "i mandags" can only be meant in one way.</summary>
    private static bool ReadRelative(string text) => RelativeOnly().IsMatch(text);

    private static string[] SeasonNames(string text) =>
        SeasonWord().Match(text) is { Success: true } word
            ? Array.Find(SeasonsInNames, names => Array.Exists(names, name => word.Value.StartsWith(name, StringComparison.Ordinal))) ?? []
            : [];

    /// <summary>1 to 12 for a month name in Danish or English, also shortened; otherwise 0.</summary>
    public static int MonthNumber(string word) => MonthNumbers.GetValueOrDefault(word);

    /// <summary>The month in Danish and English and shortened, or nothing when the word is not a month.</summary>
    public static IReadOnlyList<string> MonthNames(string word) => MonthNumber(word) is > 0 and var number ? MonthsByNumber[number - 1] : [];

    private readonly record struct Point(DateTime From, DateTime To, DateTime Before, DateTime After)
    {
        /// <summary>"Efter 1. oktober" keeps that day, because people are rarely that exact.</summary>
        public static Point Day(DateTime day) => new(day, day.AddDays(1), day, day);

        public static Point Span(DateTime from, DateTime to) => new(from, to, from, to);
    }

    /// <summary>A number of days, weeks, months or years back, as wide as people mean it.</summary>
    private static (DateTime Exact, DateTime From, DateTime To)? Back(DateTime today, Match match)
    {
        var word = match.Groups["n"].Value;
        if (!Numbers.TryGetValue(word, out var count) && !int.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out count))
        {
            count = 1;
        }

        var unit = match.Groups["u"].Value;
        if (unit.StartsWith('d'))
        {
            var day = today.AddDays(-count);
            return (day, day, day.AddDays(1));
        }

        if (unit[0] is 'u' or 'w')
        {
            var day = today.AddDays(-7 * count);
            return (day, day.AddDays(-3), day.AddDays(4));
        }

        if (unit[0] == 'm')
        {
            var month = new DateTime(today.Year, today.Month, 1).AddMonths(-count);
            return (today.AddMonths(-count), month, month.AddMonths(1));
        }

        if (count > 100)
        {
            return null;
        }

        var year = new DateTime(today.Year - count, 1, 1);
        return (today.AddYears(-count), year, year.AddYears(1));
    }

    private static Point? ReadMoment(string text, DateTime today)
    {
        text = Belonging().Replace(Earlier().Replace(Article().Replace(text, ""), ""), "");
        text = text.StartsWith("i gaar ", StringComparison.Ordinal) || text.StartsWith("yesterday ", StringComparison.Ordinal) ? "yesterday" : text;
        var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        var month = new DateTime(today.Year, today.Month, 1);
        var year = new DateTime(today.Year, 1, 1);

        switch (text)
        {
            case "i dag" or "idag" or "today" or "i morges" or "i formiddags" or "i eftermiddags":
                return Point.Day(today);
            case "i gaar" or "igaar" or "i gaars" or "i aftes" or "yesterday":
                return Point.Day(today.AddDays(-1));
            case "i forgaars" or "iforgaars":
                return Point.Day(today.AddDays(-2));
            case "i weekenden" or "the weekend" or "in the weekend" or "on the weekend":
                return Weekend(0);
            case "forleden" or "forleden dag" or "forleden uge" or "the other day":
                return Point.Span(today.AddDays(-14), today.AddDays(1));
            case "i aar":
                return Point.Span(year, year.AddYears(1));
            case "i fjor":
                return Point.Span(year.AddYears(-1), year);
        }

        if (Which().Match(text) is { Success: true } which)
        {
            var back = which.Groups["w"].Value is "denne" or "dette" or "this" ? 0 : -1;
            var unit = which.Groups["u"].Value;
            switch (unit)
            {
                case "uge" or "week":
                    return Point.Span(monday.AddDays(7 * back), monday.AddDays((7 * back) + 7));
                case "maaned" or "month":
                    return Point.Span(month.AddMonths(back), month.AddMonths(back + 1));
                case "aar" or "year":
                    return Point.Span(year.AddYears(back), year.AddYears(back + 1));
                case "weekend":
                    return Weekend(which.Groups["w"].Value is "denne" or "this" ? 0 : -1);
                case "semester":
                    // Spring from February, autumn from August.
                    var start = today.Month switch
                    {
                        1 => new DateTime(today.Year - 1, 8, 1),
                        < 8 => new DateTime(today.Year, 2, 1),
                        _ => new DateTime(today.Year, 8, 1),
                    };
                    return Point.Span(start.AddMonths(6 * back), start.AddMonths((6 * back) + 6));
            }

            if (MonthNumber(unit) is > 0 and var number)
            {
                // In November "sidste november" is the one a year ago.
                var isLast = back < 0 ? number < today.Month : number <= today.Month;
                var first = new DateTime(isLast ? today.Year : today.Year - 1, number, 1);
                return Point.Span(first, first.AddMonths(1));
            }

            if (ReadSeason(unit, today) is { } season)
            {
                return back < 0 && season.To > today ? ReadSeason(unit, season.From.AddDays(-1)) : season;
            }
        }

        if (WeekdayName().Match(text) is { Success: true } weekday)
        {
            var wanted = DayNumber(weekday.Groups["d"].Value);
            var back = ((int)today.DayOfWeek - wanted + 7) % 7;
            return Point.Day(today.AddDays(back == 0 ? -7 : -back));
        }

        return ReadSeason(text, today) ?? ReadDate(text, today);

        // The latest one that has begun. On a Saturday "sidste weekend" is the one before.
        Point Weekend(int back)
        {
            var saturday = monday.AddDays(5) <= today ? monday.AddDays(5 + (7 * back)) : monday.AddDays(-2);
            return Point.Span(saturday, saturday.AddDays(2));
        }
    }

    private static Point? ReadDate(string text, DateTime today)
    {
        if (IsoDate().Match(text) is { Success: true } iso)
        {
            return MakeDay(Int(iso, "y"), Int(iso, "m"), Int(iso, "d"), today);
        }

        if (NumericDate().Match(text) is { Success: true } numeric)
        {
            var shortYear = Int(numeric, "y");
            return MakeDay(shortYear is > 0 and < 100 ? shortYear + 2000 : shortYear, Int(numeric, "m"), Int(numeric, "d"), today);
        }

        if (NamedDate().Match(text) is { Success: true } named)
        {
            return MakeDay(Int(named, "y"), MonthNumber(named.Groups["m"].Value), Int(named, "d"), today);
        }

        if (WholeMonth().Match(text) is { Success: true } whole)
        {
            var number = MonthNumber(whole.Groups["m"].Value);
            var year = Int(whole, "y");
            var start = new DateTime(year > 0 ? year : number <= today.Month ? today.Year : today.Year - 1, number, 1);
            return whole.Groups["part"].Value switch
            {
                "" => Point.Span(start, start.AddMonths(1)),
                "slutningen" or "slut" or "end" => Point.Span(start.AddDays(19), start.AddMonths(1)),
                "midten" or "midt" or "middle" => Point.Span(start.AddDays(9), start.AddDays(20)),
                _ => Point.Span(start, start.AddDays(10)),
            };
        }

        if (WholeYear().Match(text) is { Success: true } wholeYear)
        {
            var start = new DateTime(Int(wholeYear, "y"), 1, 1);
            return Point.Span(start, start.AddYears(1));
        }

        return null;
    }

    /// <summary>The latest one that has begun.</summary>
    private static Point? ReadSeason(string word, DateTime today)
    {
        word = word.StartsWith("on ", StringComparison.Ordinal) ? word[3..] : word;
        var said = SeasonYear().Match(word) is { Success: true } match ? Int(match, "y") : 0;
        word = said > 0 ? word[..^5] : word;
        Func<int, Point>? of = word switch
        {
            "christmas eve" => year => Point.Day(new(year, 12, 24)),
            "christmas day" => year => Point.Day(new(year, 12, 25)),
            "boxing day" => year => Point.Day(new(year, 12, 26)),
            _ when word.StartsWith("new year", StringComparison.Ordinal) && word.EndsWith("s eve", StringComparison.Ordinal) => year => Point.Day(new(year, 12, 31)),
            _ when word.StartsWith("new year", StringComparison.Ordinal) && word.EndsWith("s day", StringComparison.Ordinal) => year => Point.Day(new(year, 1, 1)),
            "christmas" => Christmas,
            "nytaar" or "new year" => year => new(new(year - 1, 12, 30), new(year, 1, 3), new(year, 1, 1), new(year, 1, 1)),
            "easter" => Easter,
            "summer" => Months(6),
            "spring" => Months(3),
            "autumn" => Months(9),
            "winter" => Months(12),
            "jul" or "julen" or "juleferien" or "juleferie" => Christmas,
            _ when word.StartsWith("paaske", StringComparison.Ordinal) => Easter,
            _ when word.StartsWith("sommer", StringComparison.Ordinal) => Months(6),
            _ when word.StartsWith("foraar", StringComparison.Ordinal) => Months(3),
            _ when word.StartsWith("efteraar", StringComparison.Ordinal) => Months(9),
            _ when word.StartsWith("vinter", StringComparison.Ordinal) => Months(12),
            _ => null,
        };
        if (of is null)
        {
            return null;
        }

        if (said > 0)
        {
            return of(said);
        }

        for (var year = today.Year + 1; ; year--)
        {
            var season = of(year);
            if (season.From <= today)
            {
                return season;
            }
        }

        static Func<int, Point> Months(int first) => year => Point.Span(new(year, first, 1), new DateTime(year, first, 1).AddMonths(3));

        static Point Christmas(int year) => new(new(year, 12, 20), new(year + 1, 1, 3), new(year, 12, 24), new(year, 12, 26));

        static Point Easter(int year)
        {
            // Gauss' formula for Easter Sunday in the Gregorian calendar.
            int a = year % 19, b = year / 100, c = year % 100;
            var d = ((19 * a) + b - (b / 4) - ((b - ((b + 8) / 25) + 1) / 3) + 15) % 30;
            var e = (32 + (2 * (b % 4)) + (2 * (c / 4)) - d - (c % 4)) % 7;
            var f = d + e - (7 * ((a + (11 * d) + (22 * e)) / 451)) + 114;
            var sunday = new DateTime(year, f / 31, (f % 31) + 1);
            return new(sunday.AddDays(-8), sunday.AddDays(2), sunday.AddDays(-3), sunday.AddDays(2));
        }
    }

    private static Point? MakeDay(int year, int month, int day, DateTime today)
    {
        var given = year > 0;
        year = given ? year : today.Year;
        if (month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(year, month))
        {
            return null;
        }

        var date = new DateTime(year, month, day);
        if (!given && date > today)
        {
            if (day > DateTime.DaysInMonth(year - 1, month))
            {
                return null;
            }

            date = new DateTime(year - 1, month, day);
        }

        return Point.Day(date);
    }

    private static int Int(Match match, string group) =>
        match.Groups[group].Success ? int.Parse(match.Groups[group].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture) : 0;

    private static int DayNumber(string name) => name[..2] switch
    {
        "ma" or "mo" => 1,
        "ti" or "tu" => 2,
        "on" or "we" => 3,
        "to" or "th" => 4,
        "fr" => 5,
        "lo" or "sa" => 6,
        _ => 0,
    };

    [GeneratedRegex(@"\b(?:fra|mellem|from|between) (?<a>" + Moment + ") (?:til og med|til|og|to|and|-) (?<b>" + Moment + ")" + End, RegexOptions.CultureInvariant)]
    private static partial Regex Between();

    [GeneratedRegex(@"\b(?:(?:aeldre end|older than) (?<n>" + Number + ") (?<u>" + Unit + ")(?: gammel| gamle| old)?|(?:mere end|over|more than) (?<n>" + Number + ") (?<u>" + Unit + ") (?:siden|gammel|gamle|gammelt|ago|old))" + End, RegexOptions.CultureInvariant)]
    private static partial Regex OlderThan();

    [GeneratedRegex(@"\b(?:fra )?(?:for )?(?:cirka |ca |omkring |about )?(?<n>" + Number + ") (?<u>" + Unit + ") (?:siden|ago)" + End, RegexOptions.CultureInvariant)]
    private static partial Regex Ago();

    [GeneratedRegex(@"\b(?:(?:fra|i|inden for|within|from|in) )?(?:(?:de|den|det|the) )?(?:(?:sidste|seneste|last|past) (?<n>" + Number + ") (?<u>" + Unit + ")|(?:seneste|past) (?<u>" + Unit + "))" + End, RegexOptions.CultureInvariant)]
    private static partial Regex Latest();

    [GeneratedRegex(@"\b(?<p>efter|siden|since|after|foer|inden|before|indtil|until) (?<a>" + Moment + ")" + End, RegexOptions.CultureInvariant)]
    private static partial Regex Boundary();

    [GeneratedRegex(@"\b(?:(?:(?:fra|from) )?(?<a>" + Relative + ")|(?:(?:fra|i|in|from|on) )+(?<a>" + Absolute + "))" + End, RegexOptions.CultureInvariant)]
    private static partial Regex In();

    [GeneratedRegex(@"\b(?:for nylig|nylig|nyligt|paa det seneste|recently|recent|for lidt siden|just now)" + End, RegexOptions.CultureInvariant)]
    private static partial Regex Recently();

    /// <summary>"Min første lønseddel" is the oldest one, but "mit første semester" is number one.</summary>
    [GeneratedRegex(@"\b(?:(?<=\b(?:min|mit|mine|my|our|vores) )(?:aller|very )?(?:foerste|first)|allerfoerste|very first)(?! (?:semester|aar|year|kvartal|quarter|uge|week|del|part|kapitel|chapter)\b)" + End, RegexOptions.CultureInvariant)]
    private static partial Regex First();

    [GeneratedRegex(@"\b(?:" + Season + @")\b", RegexOptions.CultureInvariant)]
    private static partial Regex SeasonWord();

    [GeneratedRegex("^(?:tidligere |earlier )", RegexOptions.CultureInvariant)]
    private static partial Regex Earlier();

    /// <summary>"Sidste uges" and "last week's". The words that may end in s by themselves are not followed by it here.</summary>
    [GeneratedRegex("(?<=\\b(?:uge|maaned|aar|week|month|year|semester|weekend|" + Month + "))['’]?s$", RegexOptions.CultureInvariant)]
    private static partial Regex Belonging();

    [GeneratedRegex(@" (?<y>20\d\d)$", RegexOptions.CultureInvariant)]
    private static partial Regex SeasonYear();

    [GeneratedRegex(@"\b(?:\d{1,3} )?(?:sidste nye|nyeste|seneste|sidste|sidst aendrede|sidst|newest|latest|most recent|last)" + End, RegexOptions.CultureInvariant)]
    private static partial Regex Newest();

    [GeneratedRegex(@"\b(?:\d{1,3} )?(?:aeldste|oldest)" + End, RegexOptions.CultureInvariant)]
    private static partial Regex Oldest();

    [GeneratedRegex("^(?:" + Relative + ")$", RegexOptions.CultureInvariant)]
    private static partial Regex RelativeOnly();

    [GeneratedRegex(@"\b20\d\d$", RegexOptions.CultureInvariant)]
    private static partial Regex YearInText();

    [GeneratedRegex("^(?:fra|from) ", RegexOptions.CultureInvariant)]
    private static partial Regex FromTime();

    /// <summary>Common verbs in a form that says it has happened.</summary>
    [GeneratedRegex(@"\b(?:var|havde|lavede|skrev|fik|koebte|tog|sendte|blev|kom|gik|betalte|gjorde|arbejdede|brugte|tjente|hentede|downloadede|gemte|afleverede|modtog|solgte|saa|sagde|skete|rejste|spiste|laeste|moedte|holdt|gav|was|were|had|did|made|wrote|got|bought|took|sent|paid|went|came|saved|worked|used|earned|happened|downloaded|received)\b", RegexOptions.CultureInvariant)]
    private static partial Regex PastTense();

    /// <summary>Signs that the question is about what is going to happen.</summary>
    [GeneratedRegex(@"\b(?:skal|hvornaar|when|will|shall|should|kommende|naeste|next)\b", RegexOptions.CultureInvariant)]
    private static partial Regex Plan();

    [GeneratedRegex(@"^(?:den|d\.|the) ", RegexOptions.CultureInvariant)]
    private static partial Regex Article();

    [GeneratedRegex("^(?:i )?(?<w>denne|dette|this|sidste|forrige|last|previous) (?<u>uge|week|maaned|month|aar|year|semester|weekend|" + Month + "|" + Season + ")$", RegexOptions.CultureInvariant)]
    private static partial Regex Which();

    [GeneratedRegex("^(?:(?:i|sidste|last|on) )?(?<d>" + Weekday + ")s?$", RegexOptions.CultureInvariant)]
    private static partial Regex WeekdayName();

    [GeneratedRegex(@"^(?<y>\d{4})-(?<m>\d{1,2})-(?<d>\d{1,2})$", RegexOptions.CultureInvariant)]
    private static partial Regex IsoDate();

    [GeneratedRegex(@"^(?<d>\d{1,2})[./-](?<m>\d{1,2})(?:[./-](?<y>\d{2,4}))?$", RegexOptions.CultureInvariant)]
    private static partial Regex NumericDate();

    [GeneratedRegex(@"^(?:(?<d>\d{1,2})(?:\.|st|nd|rd|th)? ?(?:of )?(?<m>[a-z]+)|(?<m>[a-z]+) (?<d>\d{1,2})(?:st|nd|rd|th))(?:,? (?<y>20\d\d))?$", RegexOptions.CultureInvariant)]
    private static partial Regex NamedDate();

    [GeneratedRegex("^(?:(?<part>[a-z]+) (?:af|i|of|in) )?(?<m>" + Month + @")(?: (?<y>20\d\d))?$", RegexOptions.CultureInvariant)]
    private static partial Regex WholeMonth();

    [GeneratedRegex(@"^(?:aaret |aar )?(?<y>20\d\d)$", RegexOptions.CultureInvariant)]
    private static partial Regex WholeYear();
}
