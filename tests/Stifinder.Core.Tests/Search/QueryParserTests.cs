using Stifinder.Core.Model;
using Stifinder.Core.Search;
using Stifinder.Core.Text;

namespace Stifinder.Core.Tests.Search;

public class QueryParserTests
{
    internal static readonly TimeZoneInfo Copenhagen = TimeZoneInfo.FindSystemTimeZoneById("Europe/Copenhagen");
    private static readonly DateTime Now = new(2026, 11, 20, 10, 30, 0); // a Friday
    private readonly QueryParser _parser = new(Copenhagen);

    private SearchQuery Parse(string question) => _parser.Parse(question, Now);

    private static string[] Labels(SearchQuery query) => [.. query.Groups.Select(group => group.Label)];

    private static DateTime Utc(int year, int month, int day) =>
        TimeZoneInfo.ConvertTimeToUtc(new DateTime(year, month, day, 0, 0, 0, DateTimeKind.Unspecified), Copenhagen);

    private static double Weight(TermGroup group, string word) =>
        group.Alternatives.FirstOrDefault(term => term.Text == TextNormalizer.Normalize(word))?.Weight ?? 0;

    // ---- Words ----

    [Theory]
    [InlineData("find min kontrakt fra novafikt", "kontrakt|novafikt")]
    [InlineData("find medarbejderhåndbogen", "medarbejderhåndbogen")]
    [InlineData("kan du finde den der ting om skat?", "skat")]
    [InlineData("Hvor er mit pas", "pas")]
    [InlineData("vis mig det som jeg skrev til banken", "banken")]
    [InlineData("where is my resume", "resume")]
    [InlineData("SU", "SU")]
    [InlineData("P3", "P3")]
    [InlineData("kontrakt kontrakt", "kontrakt")]
    [InlineData("hvor meget moms", "moms")]
    public void Filler_words_are_left_out(string question, string labels) =>
        Assert.Equal(labels.Split('|'), Labels(Parse(question)));

    [Fact]
    public void Only_filler_is_searched_as_it_is() => Assert.Equal(["find", "min"], Labels(Parse("find min")));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("?!")]
    public void Nothing_gives_an_empty_query(string question)
    {
        var query = Parse(question);

        Assert.True(query.IsEmpty);
        Assert.Equal(question, query.Raw);
    }

    [Theory]
    [InlineData("\"den lange rapport\" fra min gruppe")]
    [InlineData("”den lange rapport” fra min gruppe")]
    public void Quoted_text_is_one_exact_phrase(string question)
    {
        var groups = Parse(question).Groups;

        Assert.Equal(2, groups.Count);
        Assert.Equal("\"den lange rapport\"", groups[0].Label);
        Assert.Equal([new SearchTerm("den lange rapport")], groups[0].Alternatives);
        Assert.Equal("gruppe", groups[1].Label);
    }

    [Fact]
    public void A_group_has_the_typed_word_first_and_then_its_other_forms()
    {
        var group = Assert.Single(Parse("kontrakten").Groups);

        Assert.Equal(new SearchTerm("kontrakten"), group.Alternatives[0]);
        Assert.InRange(Weight(group, "kontrakt"), 0.9, 0.99);
        Assert.InRange(Weight(group, "ansættelsesaftale"), 0.4, 0.8);
        Assert.InRange(Weight(group, "contract"), 0.7, 0.95);
    }

    [Fact]
    public void The_handbook_is_found_by_its_parts_and_in_english()
    {
        var group = Assert.Single(Parse("find medarbejderhåndbogen").Groups);

        Assert.True(Weight(group, "medarbejderhåndbog") > 0.9);
        Assert.True(Weight(group, "personalehåndbog") > 0.7);
        Assert.True(Weight(group, "employee handbook") > 0.7);
        Assert.True(Weight(group, "medarbejder håndbog") > 0.5);
    }

    [Fact]
    public void An_unknown_compound_is_split()
    {
        var group = Assert.Single(Parse("mødelokaleplanen").Groups);

        Assert.True(Weight(group, "plan") > 0.2);
        Assert.True(Weight(group, "plan") < 0.7);
    }

    [Theory]
    [InlineData("employment agreement novafikt", "employment agreement|novafikt")]
    [InlineData("cover letter", "cover letter")]
    [InlineData("curriculum vitae", "curriculum vitae")]
    [InlineData("min leje kontrakt", "leje kontrakt")] // written in two words by mistake
    public void Words_that_belong_together_are_one_group(string question, string labels) =>
        Assert.Equal(labels.Split('|'), Labels(Parse(question)));

    [Fact]
    public void Alternatives_are_normalized_and_unique()
    {
        foreach (var question in (string[])["ansøgning", "årsopgørelse", "slides", "CV'et", "skærmbilleder", "lønsedlerne"])
        {
            var group = Parse(question).Groups[0];
            Assert.Equal(group.Alternatives.Count, group.Alternatives.Select(term => term.Text).Distinct().Count());
            Assert.All(group.Alternatives, term => Assert.Equal(TextNormalizer.Normalize(term.Text), term.Text));
            Assert.All(group.Alternatives, term => Assert.InRange(term.Weight, 0.01, 1));
        }
    }

    [Theory]
    [InlineData("noter fra tredje semester", "tredje", "3")]
    [InlineData("report from second semester", "second", "2")]
    [InlineData("andet kapitel", "andet", "2")]
    public void Ordinals_are_also_numbers(string question, string label, string number)
    {
        var group = Assert.Single(Parse(question).Groups, group => group.Label == label);

        Assert.InRange(Weight(group, number), 0.3, 0.69);
    }

    [Theory]
    [InlineData("noter fra 3. semester", "3", "3 semester")]
    [InlineData("notes from third semester", "third", "3 semester")]
    [InlineData("statistik uge 47", "47", "uge 47")]
    [InlineData("bilag 3", "3", "bilag 3")]
    public void A_number_belongs_to_its_noun(string question, string label, string phrase)
    {
        var group = Assert.Single(Parse(question).Groups, group => group.Label == label);

        Assert.True(Weight(group, phrase) >= 0.85);
    }

    [Theory]
    [InlineData("faktura 1012", "1012")]
    [InlineData("scan_0012", "0012")]
    public void Long_numbers_are_names(string question, string number) =>
        Assert.Equal(1, Weight(Parse(question).Groups[1], number));

    [Fact]
    public void Something_else_is_not_number_two() => Assert.Equal(["rapport"], Labels(Parse("en rapport om noget andet")));

    [Fact]
    public void Words_for_the_edition_help_but_are_no_demand()
    {
        var groups = Parse("den endelige rapport").Groups;

        Assert.All(groups[0].Alternatives, term => Assert.True(term.Weight < 0.7));
        Assert.Equal(1, groups[1].Alternatives[0].Weight);
    }

    // ---- Kinds ----

    [Theory]
    [InlineData("pdf", FileKind.Pdf)]
    [InlineData("pdf'er", FileKind.Pdf)]
    [InlineData("pdf-filer", FileKind.Pdf)]
    [InlineData("excel", FileKind.Spreadsheet)]
    [InlineData("excel-ark", FileKind.Spreadsheet)]
    [InlineData("regnearket", FileKind.Spreadsheet)]
    [InlineData("powerpoint", FileKind.Presentation)]
    [InlineData("billeder", FileKind.Image)]
    [InlineData("foto", FileKind.Image)]
    [InlineData("videoer", FileKind.Video)]
    [InlineData("lydfiler", FileKind.Audio)]
    [InlineData("zip", FileKind.Archive)]
    [InlineData("zip-filen", FileKind.Archive)]
    [InlineData("mapper", FileKind.Folder)]
    [InlineData("installationsfil", FileKind.Installer)]
    public void Kinds_are_filters(string question, FileKind kind)
    {
        var query = Parse(question);

        Assert.Equal([kind], query.Kinds);
        Assert.Empty(query.Groups);
    }

    [Theory]
    [InlineData(".docx", "docx")]
    [InlineData("*.pdf", "pdf")]
    [InlineData("java-filer", "java")]
    [InlineData("java filer", "java")]
    [InlineData("c#", "cs")]
    [InlineData("c# filer", "cs")]
    [InlineData("svg", "svg")]
    public void Extensions_are_filters(string question, string extension)
    {
        var query = Parse(question);

        Assert.Contains(extension, query.Extensions);
        Assert.Empty(query.Groups);
    }

    [Fact]
    public void Word_means_word_documents()
    {
        var query = Parse("word-dokument med budget");

        Assert.Contains("docx", query.Extensions);
        Assert.DoesNotContain("pdf", query.Extensions);
        Assert.Equal(["budget"], Labels(query));
    }

    [Fact]
    public void A_whole_file_name_can_be_typed()
    {
        var query = Parse("kontrakt_novafikt.pdf");

        Assert.Equal(["kontrakt", "novafikt"], Labels(query));
        Assert.Equal(["pdf"], query.Extensions);
    }

    [Theory]
    [InlineData("slides", ".pptx")] // lecture slides are often PDFs, so this is not a filter
    [InlineData("præsentation", ".pptx")]
    [InlineData("program", ".exe")]
    [InlineData("java eksamen", ".java")]
    public void Vague_kinds_point_at_extensions_without_leaving_files_out(string question, string extension)
    {
        var query = Parse(question);

        Assert.Empty(query.Kinds);
        Assert.Empty(query.Extensions);
        Assert.Contains(query.Groups[0].Alternatives, term => term.Text == extension);
    }

    [Fact]
    public void Screenshots_are_pictures_with_known_names()
    {
        var query = Parse("skærmbilleder");

        Assert.Equal([FileKind.Image], query.Kinds);
        var group = Assert.Single(query.Groups);
        Assert.True(Weight(group, "skærmbillede") > 0.8);
        Assert.True(Weight(group, "screenshot") > 0.8);
        Assert.True(Weight(group, "snip") > 0.8);
    }

    [Fact]
    public void Asking_for_a_folder_makes_other_kinds_ordinary_words()
    {
        var query = Parse("mappen med billeder fra ferien");

        Assert.Equal([FileKind.Folder], query.Kinds);
        Assert.Equal(["billeder", "ferien"], Labels(query));
    }

    [Fact]
    public void Documents_is_a_filter_only_when_it_stands_alone()
    {
        Assert.Contains(FileKind.Pdf, Parse("dokumenter fra i går").Kinds);
        Assert.Contains(FileKind.Document, Parse("dokumenter fra i går").Kinds);
        Assert.Empty(Parse("dokumentet om forsikring").Kinds);
        Assert.Equal(["forsikring"], Labels(Parse("dokumentet om forsikring")));
    }

    // ---- Time ----

    public static TheoryData<string, string?, string?> Periods => new()
    {
        { "pdf fra i dag", "2026-11-20", "2026-11-21" },
        { "pdf fra i går", "2026-11-19", "2026-11-20" },
        { "pdf fra igår", "2026-11-19", "2026-11-20" },
        { "pdf from yesterday", "2026-11-19", "2026-11-20" },
        { "pdf from christmas eve", "2025-12-24", "2025-12-25" },
        { "pdf on boxing day", "2025-12-26", "2025-12-27" },
        { "pdf from new year's eve", "2025-12-31", "2026-01-01" },
        { "pdf from christmas day 2024", "2024-12-25", "2024-12-26" },
        { "pdf fra i forgårs", "2026-11-18", "2026-11-19" },
        { "pdf fra denne uge", "2026-11-16", "2026-11-23" },
        { "pdf fra i sidste uge", "2026-11-09", "2026-11-16" },
        { "pdf from last week", "2026-11-09", "2026-11-16" },
        { "pdf fra denne måned", "2026-11-01", "2026-12-01" },
        { "pdf fra sidste måned", "2026-10-01", "2026-11-01" },
        { "pdf fra i år", "2026-01-01", "2027-01-01" },
        { "pdf fra sidste år", "2025-01-01", "2026-01-01" },
        { "pdf for 3 dage siden", "2026-11-17", "2026-11-18" },
        { "pdf fra for tre dage siden", "2026-11-17", "2026-11-18" },
        { "pdf for 2 uger siden", "2026-11-03", "2026-11-10" },
        { "pdf for to måneder siden", "2026-09-01", "2026-10-01" },
        { "pdf for et år siden", "2025-01-01", "2026-01-01" },
        { "pdf fra de sidste 14 dage", "2026-11-06", null },
        { "pdf fra de seneste 3 måneder", "2026-08-20", null },
        { "pdf fra den seneste uge", "2026-11-13", null },
        { "pdf fra november", "2026-11-01", "2026-12-01" },
        { "pdf fra december", "2025-12-01", "2026-01-01" }, // the latest December that has begun
        { "pdf i december 2025", "2025-12-01", "2026-01-01" },
        { "pdf i 2025", "2025-01-01", "2026-01-01" },
        { "pdf fra 2025", "2025-01-01", "2026-01-01" },
        { "pdf efter 1. oktober", "2026-10-01", null },
        { "pdf efter den 1. oktober 2025", "2025-10-01", null },
        { "pdf før 3/11", null, "2026-11-03" },
        { "pdf fra 3. november", "2026-11-03", "2026-11-04" },
        { "pdf fra den 03.11.2026", "2026-11-03", "2026-11-04" },
        { "pdf fra 2026-11-03", "2026-11-03", "2026-11-04" },
        { "pdf før jul", null, "2025-12-24" },
        { "pdf siden mandag", "2026-11-16", null },
        { "pdf fra i mandags", "2026-11-16", "2026-11-17" },
        { "pdf fra i fredags", "2026-11-13", "2026-11-14" }, // today is Friday, so it is a week ago
        { "pdf efter 1. september og før 1. oktober", "2026-09-01", "2026-10-01" },
        { "pdf mellem 1. september og 3. oktober", "2026-09-01", "2026-10-04" },
        { "pdf fra august til oktober", "2026-08-01", "2026-11-01" },
        { "pdf fra i sommer", "2026-06-01", "2026-09-01" },
        { "pdf siden 2025", "2025-01-01", null },
        { "pdf efter 2024", "2025-01-01", null },
        { "pdf før 2024", null, "2024-01-01" },
        { "pdf fra slutningen af oktober", "2026-10-20", "2026-11-01" },
        { "pdf ældre end 2 år", null, "2024-11-20" },
    };

    [Theory]
    [MemberData(nameof(Periods))]
    public void Time_in_words_becomes_a_period_in_utc(string question, string? from, string? to)
    {
        var query = Parse(question);

        Assert.Equal((Day(from), Day(to)), (query.FromUtc, query.ToUtc));
        Assert.Empty(query.Groups);
        Assert.Equal([FileKind.Pdf], query.Kinds);

        static DateTime? Day(string? text) => text is null
            ? null
            : TimeZoneInfo.ConvertTimeToUtc(DateTime.Parse(text, System.Globalization.CultureInfo.InvariantCulture), Copenhagen);
    }

    // It is Friday 20 November 2026.
    [Theory]
    [InlineData("filer fra juli 2026", "2026-07-01", "2026-08-01")] // and not from jul 2026
    [InlineData("dokumenter fra juli 2025", "2025-07-01", "2025-08-01")]
    [InlineData("files from july 2025", "2025-07-01", "2025-08-01")]
    [InlineData("filer fra jul 2025", "2025-12-20", "2026-01-03")]
    [InlineData("billeder fra sommeren 2025", "2025-06-01", "2025-09-01")]
    [InlineData("filer fra efteråret 2024", "2024-09-01", "2024-12-01")]
    [InlineData("pictures from summer 2025", "2025-06-01", "2025-09-01")]
    [InlineData("sidste måneds filer", "2026-10-01", "2026-11-01")]
    [InlineData("sidste uges filer", "2026-11-09", "2026-11-16")]
    [InlineData("last week's files", "2026-11-09", "2026-11-16")]
    [InlineData("sidste års billeder", "2025-01-01", "2026-01-01")]
    [InlineData("filer fra i weekenden", "2026-11-14", "2026-11-16")]
    [InlineData("filer fra sidste weekend", "2026-11-14", "2026-11-16")]
    [InlineData("billeder jeg tog i sidste weekend", "2026-11-14", "2026-11-16")]
    [InlineData("files from last weekend", "2026-11-14", "2026-11-16")]
    [InlineData("filer fra sidste december", "2025-12-01", "2026-01-01")]
    [InlineData("filer fra sidste november", "2025-11-01", "2025-12-01")] // not this one
    [InlineData("filer fra tidligere i dag", "2026-11-20", "2026-11-21")]
    [InlineData("filer jeg gemte forleden", "2026-11-06", "2026-11-21")]
    public void More_ways_to_say_when(string question, string from, string to)
    {
        var query = Parse(question);

        Assert.Equal(Utc(DateOnly.Parse(from, System.Globalization.CultureInfo.InvariantCulture)), query.FromUtc);
        Assert.Equal(Utc(DateOnly.Parse(to, System.Globalization.CultureInfo.InvariantCulture)), query.ToUtc);
        Assert.Empty(query.Groups);
    }

    [Theory]
    [InlineData("min første lønseddel", SortOrder.Oldest)]
    [InlineData("my very first payslip", SortOrder.Oldest)]
    [InlineData("min første semesteropgave", SortOrder.Oldest)]
    [InlineData("mit første semester", SortOrder.Relevance)] // that is number one
    [InlineData("sidste nye rapport", SortOrder.Newest)]
    [InlineData("filer jeg har åbnet for nylig", SortOrder.Newest)]
    [InlineData("recent files", SortOrder.Newest)]
    public void First_and_last_are_an_order(string question, SortOrder expected) => Assert.Equal(expected, Parse(question).Sort);

    [Theory]
    [InlineData("det sidste jeg hentede", "Downloads")]
    [InlineData("hvad downloadede jeg i tirsdags", "Downloads")]
    [InlineData("pdf'er hentet i sidste uge", "Downloads")]
    [InlineData("files i downloaded yesterday", "Downloads")]
    [InlineData("kontrakten jeg hentede i går", null)] // it may have been moved since
    public void What_was_downloaded_is_in_downloads(string question, string? folder) => Assert.Equal(folder, Parse(question).FolderHint);

    [Theory]
    [InlineData("nyeste pdf", SortOrder.Newest)]
    [InlineData("den seneste pdf", SortOrder.Newest)]
    [InlineData("min sidste pdf", SortOrder.Newest)]
    [InlineData("latest pdf", SortOrder.Newest)]
    [InlineData("ældste pdf", SortOrder.Oldest)]
    [InlineData("største pdf", SortOrder.Largest)]
    [InlineData("pdf", SortOrder.Relevance)]
    public void Order_in_words(string question, SortOrder expected)
    {
        var query = Parse(question);

        Assert.Equal(expected, query.Sort);
        Assert.Empty(query.Groups);
    }

    [Fact]
    public void From_a_company_is_not_a_time()
    {
        var query = Parse("kontrakt fra novafikt");

        Assert.Null(query.FromUtc);
        Assert.Null(query.ToUtc);
    }

    [Theory]
    [InlineData("eksamen 2025", "2025")]
    [InlineData("lønseddel oktober", "oktober")]
    public void A_bare_year_or_month_helps_the_ranking_without_leaving_files_out(string question, string label)
    {
        var query = Parse(question);

        Assert.False(query.HasFilters);
        var group = Assert.Single(query.Groups, group => group.Label == label);
        Assert.All(group.Alternatives, term => Assert.True(term.Weight < 0.7));
    }

    // ---- Size ----

    private const long Mb = 1024 * 1024;

    [Theory]
    [InlineData("filer over 1 GB", 1024.0, null)]
    [InlineData("filer på over 1 gb", 1024.0, null)]
    [InlineData("filer over 1gb", 1024.0, null)]
    [InlineData("filer der fylder mere end 1,5 gigabyte", 1536.0, null)]
    [InlineData("filer der er større end 500 mb", 500.0, null)]
    [InlineData("filer på mindst 20 megabyte", 20.0, null)]
    [InlineData("alle filer der fylder over en halv gigabyte", 512.0, null)]
    [InlineData("filer som fylder over en gigabyte", 1024.0, null)]
    [InlineData("files bigger than 500 mb", 500.0, null)]
    [InlineData("files larger than a gigabyte", 1024.0, null)]
    [InlineData("files over 2.5 GB", 2560.0, null)]
    [InlineData("files that are more than 100 megabytes", 100.0, null)]
    [InlineData("filer under 1 MB", null, 1.0)]
    [InlineData("filer der er mindre end 512 kb", null, 0.5)]
    [InlineData("files smaller than 10 MB", null, 10.0)]
    [InlineData("filer på højst 5 mb", null, 5.0)]
    [InlineData("filer mellem 10 og 50 mb", 10.0, 50.0)]
    [InlineData("filer mellem 500 mb og 2 gb", 500.0, 2048.0)]
    [InlineData("files between 10 and 50 MB", 10.0, 50.0)]
    [InlineData("filer på 4 GB", 3072.0, 5120.0)]
    [InlineData("filer på cirka 100 mb", 75.0, 125.0)]
    public void A_size_is_a_filter(string question, double? from, double? to)
    {
        var query = Parse(question);

        Assert.Empty(query.Groups);
        Assert.Equal(from is null ? null : (long)(from * Mb), query.MinSize);
        Assert.Equal(to is null ? null : (long)(to * Mb), query.MaxSize);
        Assert.True(query.HasFilters);
        Assert.Equal(from is null ? SortOrder.Relevance : SortOrder.Largest, query.Sort);
    }

    [Theory]
    [InlineData("den største video", FileKind.Video, SortOrder.Largest)]
    [InlineData("hvilken video er størst", FileKind.Video, SortOrder.Largest)]
    [InlineData("hvilken video fylder mest på min computer", FileKind.Video, SortOrder.Largest)]
    [InlineData("store videoer", FileKind.Video, SortOrder.Largest)]
    [InlineData("large videos", FileKind.Video, SortOrder.Largest)]
    [InlineData("the biggest video on my laptop", FileKind.Video, SortOrder.Largest)]
    [InlineData("small pdfs", FileKind.Pdf, SortOrder.Smallest)]
    [InlineData("små pdf'er", FileKind.Pdf, SortOrder.Smallest)]
    [InlineData("den mindste pdf", FileKind.Pdf, SortOrder.Smallest)]
    [InlineData("pdf'en der fylder mindst", FileKind.Pdf, SortOrder.Smallest)]
    [InlineData("hvilken mappe fylder mest", FileKind.Folder, SortOrder.Largest)]
    [InlineData("de ti største mapper", FileKind.Folder, SortOrder.Largest)]
    [InlineData("hvor store er mine videoer", FileKind.Video, SortOrder.Largest)]
    public void The_largest_and_the_smallest_of_a_kind(string question, FileKind kind, SortOrder sort)
    {
        var query = Parse(question);

        Assert.Empty(query.Groups);
        Assert.Equal([kind], query.Kinds);
        Assert.Equal(sort, query.Sort);
        Assert.Null(query.MinSize);
        Assert.Null(query.MaxSize);
    }

    [Theory]
    [InlineData("hvad fylder mest")]
    [InlineData("hvad fylder mest på min computer")]
    [InlineData("hvad er det der fylder så meget")]
    [InlineData("hvad tager al min plads")]
    [InlineData("hvad er det der tager så meget plads")]
    [InlineData("hvad optager mest plads på harddisken")]
    [InlineData("hvad bruger mest plads")]
    [InlineData("store filer")]
    [InlineData("top 10 største filer")]
    [InlineData("de fem største filer på hele computeren")]
    [InlineData("mine tungeste filer")]
    [InlineData("what is taking up all my space")]
    [InlineData("what takes up the most space on my pc")]
    [InlineData("biggest files")]
    [InlineData("what uses the most disk space")]
    [InlineData("min harddisk er fuld")]
    [InlineData("filer der er for store")]
    [InlineData("hvad kan jeg slette for at få plads")]
    [InlineData("jeg mangler plads på computeren")]
    [InlineData("i need to free up some space")]
    [InlineData("what's eating my disk")]
    [InlineData("sorter efter størrelse")]
    [InlineData("files sorted by size")]
    public void Whatever_takes_the_space(string question)
    {
        var query = Parse(question);

        Assert.Empty(query.Groups);
        Assert.Empty(query.Kinds);
        Assert.Equal(SortOrder.Largest, query.Sort);
    }

    [Theory]
    [InlineData("tomme filer")]
    [InlineData("empty files")]
    [InlineData("filer på 0 kb")]
    [InlineData("find en tom fil")]
    public void Empty_files_have_no_size(string question)
    {
        var query = Parse(question);

        Assert.Empty(query.Groups);
        Assert.Equal(0, query.MaxSize);
    }

    [Theory]
    [InlineData("hvor meget fylder ubuntu", "ubuntu")]
    [InlineData("hvor stor er min rapport", "rapport")]
    [InlineData("how big is the report", "report")]
    [InlineData("rapporten på 23 mb", "rapporten")]
    public void The_size_of_one_thing_is_about_that_thing(string question, string label) =>
        Assert.Equal([label], Labels(Parse(question)));

    [Theory]
    [InlineData("mobilabonnement 10 gb")]
    [InlineData("kvittering iphone 128 gb")]
    [InlineData("alle over 18 år")]
    [InlineData("den store rapport")]
    [InlineData("mindst 3 referencer")]
    [InlineData("kvittering på min computer")]
    [InlineData("tomme flasker")]
    [InlineData("få plads i børnehaven")]
    public void Other_numbers_and_sizes_are_words(string question)
    {
        var query = Parse(question);

        Assert.Null(query.MinSize);
        Assert.Null(query.MaxSize);
        Assert.Equal(SortOrder.Relevance, query.Sort);
        Assert.NotEmpty(query.Groups);
    }

    [Fact]
    public void Size_goes_with_words_and_places_and_times()
    {
        var query = Parse("videoer fra norge over 100 mb i downloads fra sidste år");

        Assert.Equal(["norge"], Labels(query));
        Assert.Equal([FileKind.Video], query.Kinds);
        Assert.Equal(100 * Mb, query.MinSize);
        Assert.Equal("Downloads", query.FolderHint);
        Assert.Equal(Utc(2025, 1, 1), query.FromUtc);
        Assert.Equal(SortOrder.Relevance, query.Sort);
    }

    [Fact]
    public void Everywhere_is_not_a_word_to_look_for()
    {
        Assert.Empty(Parse("alle pdf'er på min computer").Groups);
        Assert.Empty(Parse("all videos on my computer").Groups);
        Assert.Equal(["kvittering", "computer"], Labels(Parse("kvittering på min computer")));
    }

    // ---- Places ----

    [Theory]
    [InlineData("pdf i downloads", "Downloads")]
    [InlineData("pdf i overførsler", "Downloads")]
    [InlineData("pdf på skrivebordet", "Skrivebord")]
    [InlineData("pdf i dokumenter", "Dokumenter")]
    [InlineData("pdf i mappen P3", "P3")]
    [InlineData("pdf i P3-mappen", "P3")]
    [InlineData("pdf i github", "GitHub")]
    [InlineData("pdf in the folder Novafikt", "Novafikt")]
    [InlineData("pdf i mappen \"Fjordby Cykler\"", "Fjordby Cykler")]
    public void Places_are_filters(string question, string folder)
    {
        var query = Parse(question);

        Assert.Equal(folder, query.FolderHint);
        Assert.Empty(query.Groups);
        Assert.Equal([FileKind.Pdf], query.Kinds);
    }

    [Theory]
    [InlineData("spejdermappen", "spejder")]
    [InlineData("min skattemappe", "skatte")]
    [InlineData("mappen med mine billeder", "billeder")]
    public void A_folder_may_be_named_in_one_word(string question, string label)
    {
        var query = Parse(question);

        Assert.Equal([label], Labels(query));
        Assert.Equal([FileKind.Folder], query.Kinds);
    }

    [Theory]
    [InlineData("noter i studiemappen", "studie")]
    [InlineData("noter fra min jobmappe", null)] // "mappe" without -n is not a known place
    [InlineData("noter i skattemappen", "skat")]
    [InlineData("noter i musik mappen", "Musik")]
    public void A_place_may_be_named_in_one_word(string question, string? folder)
    {
        var query = Parse(question);

        Assert.Equal(folder, query.FolderHint);
        Assert.Contains("noter", Labels(query));
    }

    [Theory]
    [InlineData("mit bogklub projekt")]
    [InlineData("the bogklub repo")]
    [InlineData("bogklub appen")]
    public void Project_is_what_it_is_and_not_what_it_is_called(string question)
    {
        var query = Parse(question);

        Assert.Equal(2, query.Groups.Count);
        Assert.Single(query.Groups, group => group.IsProject && group.Alternatives.All(term => term.Weight < Demand));
    }

    [Theory]
    [InlineData("projekt")]
    [InlineData("mit projekt fra 2025")]
    [InlineData("app")]
    public void Project_alone_is_a_word_like_any_other(string question) =>
        Assert.All(Parse(question).Groups, group => Assert.False(group.IsProject));

    [Theory]
    [InlineData("menu doc", "docx")]
    [InlineData("the menu doc on my desktop", "docx")]
    [InlineData("menu doc", "doc")]
    public void A_doc_is_any_word_document(string question, string extension) => Assert.Contains(extension, Parse(question).Extensions);

    [Theory]
    [InlineData("hvor ligger mine opskrifter", true)]
    [InlineData("where are my recipes", true)]
    [InlineData("hvor har jeg lagt alle opskrifterne", true)]
    [InlineData("hvor ligger min kontrakt", false)]
    [InlineData("where have I been putting everything for the wedding", true)]
    [InlineData("where did I save the recipes", true)]
    [InlineData("where did I save the recipe", false)]
    [InlineData("where do we keep all the receipts", true)]
    [InlineData("where is my recipe", false)]
    [InlineData("mine opskrifter", false)]
    [InlineData("hvor meget moms", false)]
    public void Where_many_things_are_may_be_a_folder(string question, bool expected) => Assert.Equal(expected, Parse(question).AsksWhereAll);

    [Fact]
    public void Everything_at_once()
    {
        var query = Parse("største billeder af cyklen i downloads fra sidste måned");

        Assert.Equal(["cyklen"], Labels(query));
        Assert.Equal([FileKind.Image], query.Kinds);
        Assert.Equal("Downloads", query.FolderHint);
        Assert.Equal(SortOrder.Largest, query.Sort);
        Assert.Equal(Utc(2026, 10, 1), query.FromUtc);
        Assert.Equal(Utc(2026, 11, 1), query.ToUtc);
    }

    [Fact]
    public void Raw_is_the_question_as_it_was_written() => Assert.Equal("Find  MIN kontrakt?", Parse("Find  MIN kontrakt?").Raw);

    // ---- Claude's reading ----

    [Theory]
    [InlineData("den fil jeg arbejdede på i går aftes")]
    [InlineData("i går eftermiddags")]
    [InlineData("the file i worked on yesterday evening")]
    public void A_part_of_yesterday_is_yesterday(string question)
    {
        var query = Parse(question);

        Assert.Empty(query.Groups);
        Assert.Equal(Utc(2026, 11, 19), query.FromUtc);
        Assert.Equal(Utc(2026, 11, 20), query.ToUtc);
    }

    [Theory]
    [InlineData("de 3 største billeder", SortOrder.Largest)]
    [InlineData("de 10 nyeste billeder", SortOrder.Newest)]
    [InlineData("the 5 oldest pictures", SortOrder.Oldest)]
    public void How_many_is_not_something_to_search_for(string question, SortOrder sort)
    {
        var query = Parse(question);

        Assert.Empty(query.Groups);
        Assert.Equal([FileKind.Image], query.Kinds);
        Assert.Equal(sort, query.Sort);
    }

    // ---- What a word is worth ----

    private const double Demand = 0.7; // from here a file must have the word

    [Theory]
    [InlineData("forny kørekort", "forny", "kørekort")]
    [InlineData("hvornår skal jeg indsende selvangivelsen", "indsende", "selvangivelsen")]
    [InlineData("den attest jeg sendte til skolen", null, "attest")]
    [InlineData("garantien der dækker telefonen", "dækker", "telefonen")]
    [InlineData("renew my passport", "renew", "passport")]
    [InlineData("det jeg betalte for vaskemaskinen", "betalte", "vaskemaskinen")]
    public void What_you_do_with_a_thing_counts_less_than_the_thing(string question, string? verb, string thing)
    {
        var groups = Parse(question).Groups.ToDictionary(group => group.Label);

        Assert.True(groups[thing].Alternatives.Max(term => term.Weight) >= Demand);
        if (verb is not null)
        {
            Assert.InRange(groups[verb].Alternatives.Max(term => term.Weight), 0.3, Demand - 0.01);
        }
    }

    [Theory]
    [InlineData("hvor kan jeg vulkanisere dæk", "vulkanisere")]
    [InlineData("tid til at galvanisere rør", "galvanisere")]
    public void A_verb_nobody_put_on_a_list_is_known_by_its_place(string question, string verb) =>
        Assert.True(Parse(question).Groups.Single(group => group.Label == verb).Alternatives.Max(term => term.Weight) < Demand);

    [Theory]
    [InlineData("hvornår skal jeg arbejde", "arbejde")] // a thing as much as something one does
    [InlineData("rejse", "rejse")]
    [InlineData("svar fra skolen", "svar")]
    [InlineData("hvor skal vi på ferie", "ferie")]
    public void Words_that_are_things_too_keep_their_weight(string question, string word) =>
        Assert.True(Parse(question).Groups.Single(group => group.Label == word).Alternatives.Max(term => term.Weight) >= Demand);

    [Theory]
    [InlineData("noter til kemi", "noter", "kemi")]
    [InlineData("brevet fra skolen", "brevet", "skolen")]
    [InlineData("oversigt over abonnementer", "oversigt", "abonnementer")]
    [InlineData("den nye telefon", "nye", "telefon")]
    public void The_form_of_a_paper_counts_less_than_its_subject(string question, string form, string subject)
    {
        var groups = Parse(question).Groups.ToDictionary(group => group.Label);

        Assert.True(groups[form].Alternatives.Max(term => term.Weight) < Demand);
        Assert.True(groups[subject].Alternatives.Max(term => term.Weight) >= Demand);
    }

    [Theory]
    [InlineData("pensionspapirer", "pension", "papir")]
    [InlineData("skoleaftale", "skole", "aftale")]
    [InlineData("elkontrakt", "el", "kontrakt")]
    [InlineData("klatreoversigt", "klatre", "oversigt")]
    public void The_first_half_of_a_compound_says_what_a_paper_is_about(string word, string first, string last)
    {
        var group = Assert.Single(Parse(word).Groups);

        Assert.InRange(Weight(group, first), 0.5, 0.85);
        Assert.True(Weight(group, last) < Weight(group, first) - 0.2);
    }

    [Fact]
    public void The_first_half_of_a_compound_is_also_found_by_other_words() =>
        Assert.True(Weight(Assert.Single(Parse("bilpapirer").Groups), "car") > 0.4);

    [Theory]
    [InlineData("kontrakt fra novafikt", "novafikt")]
    [InlineData("min kontrakt fra min klub", "klub")]
    [InlineData("the contract from the club", "club")]
    public void Where_a_thing_is_from_is_marked(string question, string origin) =>
        Assert.Equal([origin], Parse(question).Groups.Where(group => group.IsOrigin).Select(group => group.Label));

    [Theory]
    [InlineData("kontrakt med novafikt")]
    [InlineData("fra")]
    [InlineData("kontrakt fra oktober 2025")]
    public void Other_words_are_not_marked_as_where_it_is_from(string question) =>
        Assert.DoesNotContain(Parse(question).Groups, group => group.IsOrigin);

    [Fact]
    public void A_whole_kind_of_papers_is_only_a_loose_part_of_a_compound()
    {
        var group = Assert.Single(Parse("medarbejderhåndbogen").Groups);

        Assert.True(Weight(group, "employee handbook") > 0.8);
        Assert.InRange(Weight(group, "håndbog"), 0.2, 0.35);
        Assert.InRange(Weight(group, "handbook"), 0.2, 0.35);
    }

    // ---- A time that is still to come ----

    [Theory]
    [InlineData("eksamen i december", "december")]
    [InlineData("vagter i januar", "januar")]
    [InlineData("hvad skal jeg nå i februar", "februar")]
    [InlineData("kamp i januar 2027", "januar")]
    [InlineData("middag i julen", "julen")]
    [InlineData("fly den 3. december", "december")]
    [InlineData("hvornår skal jeg til eksamen i november", "november")] // this month, and it is about a plan
    public void A_time_just_ahead_is_what_the_file_is_about_and_not_when_it_was_saved(string question, string word)
    {
        var query = Parse(question);

        Assert.Null(query.FromUtc);
        Assert.Null(query.ToUtc);
        Assert.Contains(word, Labels(query));
    }

    [Theory]
    [InlineData("noter fra december", "2025-12-01", "2026-01-01")] // "fra" is where it comes from
    [InlineData("hvad lavede jeg i december", "2025-12-01", "2026-01-01")] // it has happened
    [InlineData("photos i took in january", "2026-01-01", "2026-02-01")]
    [InlineData("noter i november", "2026-11-01", "2026-12-01")]
    [InlineData("noter i juli", "2026-07-01", "2026-08-01")] // too far ahead to be meant
    [InlineData("rejser i december 2025", "2025-12-01", "2026-01-01")]
    [InlineData("billeder fra julen", "2025-12-20", "2026-01-03")]
    public void A_time_that_has_been_is_still_when_the_file_is_from(string question, string from, string to)
    {
        var query = Parse(question);

        Assert.Equal(Utc(DateOnly.Parse(from, System.Globalization.CultureInfo.InvariantCulture)), query.FromUtc);
        Assert.Equal(Utc(DateOnly.Parse(to, System.Globalization.CultureInfo.InvariantCulture)), query.ToUtc);
    }

    private static DateTime Utc(DateOnly day) => Utc(day.Year, day.Month, day.Day);

    [Fact]
    public void Interpretation_becomes_a_query()
    {
        var query = _parser.FromInterpretation("min kontrakt", new Interpretation(
            [["Ansættelseskontrakt", "Employment Agreement"], ["Novafikt"], [], [" "]],
            [FileKind.Pdf],
            [".DOCX"],
            new DateOnly(2026, 7, 1),
            new DateOnly(2026, 7, 31),
            " Dokumenter ",
            SortOrder.Newest));

        Assert.Equal("min kontrakt", query.Raw);
        Assert.Equal(["Ansættelseskontrakt", "Novafikt"], Labels(query));
        Assert.Equal(1.0, Weight(query.Groups[0], "ansættelseskontrakt"));
        Assert.InRange(Weight(query.Groups[0], "employment agreement"), 0.7, 0.99);
        Assert.True(Weight(query.Groups[0], "ansættelsesaftale") > 0); // our own synonyms still help
        Assert.Equal([FileKind.Pdf], query.Kinds);
        Assert.Equal(["docx"], query.Extensions);
        Assert.Equal(Utc(2026, 7, 1), query.FromUtc);
        Assert.Equal(Utc(2026, 8, 1), query.ToUtc); // the last day is included
        Assert.Equal("Dokumenter", query.FolderHint);
        Assert.Equal(SortOrder.Newest, query.Sort);
    }

    [Fact]
    public void Claude_has_no_word_for_a_size_so_it_is_taken_from_the_question()
    {
        var query = _parser.FromInterpretation("videoer over 1 gb", new Interpretation([], [FileKind.Video], [], null, null, null, SortOrder.Relevance));

        Assert.Equal(1024 * Mb, query.MinSize);
        Assert.Equal(SortOrder.Largest, query.Sort);
    }

    [Fact]
    public void Interpretation_with_the_dates_swapped_still_works()
    {
        var query = _parser.FromInterpretation("x", new Interpretation(
            [], [], [], new DateOnly(2026, 7, 31), new DateOnly(2026, 7, 1), "", SortOrder.Relevance));

        Assert.Equal(Utc(2026, 7, 1), query.FromUtc);
        Assert.Equal(Utc(2026, 8, 1), query.ToUtc);
        Assert.Null(query.FolderHint);
    }

    [Fact]
    public void Odd_questions_never_throw()
    {
        foreach (var question in (string[])["\"", "*.", "i mappen", "fra", "før", "99. november", "31. februar", "for 999 år siden",
            "for 99999999999 dage siden", "\"\"", "'", "i mappen \"\"", "før 31/2", "siden", "🙂 kontrakt", "æ", "2026-13-45", new string('a', 5000), "c++", "#", "i i i i"])
        {
            Assert.NotNull(Parse(question));
        }
    }
}
