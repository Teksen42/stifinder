using Stifinder.Core.Model;
using Stifinder.Core.Search;
using Stifinder.Core.Tests.Evaluation;

namespace Stifinder.Core.Tests.Search;

public class SearchEngineTests
{
    private static readonly QueryParser Parser = new(QueryParserTests.Copenhagen);

    private static SearchResult Search(FakeFiles files, string question, int limit = 200) => Search(files.Build(), question, limit);

    private static SearchResult Search(InMemoryFileIndex index, string question, int limit = 200)
    {
        var time = new FixedTime(FakeFiles.Now);
        return new SearchEngine(index, time).Search(Parser.Parse(question, time.GetLocalNow().DateTime), limit, TestContext.Current.CancellationToken);
    }

    private static string[] Names(SearchResult result) => [.. result.Hits.Select(hit => hit.Entry.Name)];

    private static string[] Marked(string text, IReadOnlyList<TextSpan> spans) => [.. spans.Select(span => text.Substring(span.Start, span.Length))];

    // ---- Two words that belong together ----

    [Theory]
    [InlineData("knitting pattern", "Free pattern number 2204. The sleeves are for knitting in the round.")]
    [InlineData("where is the job description", "Here is a description of what the new job is about.")]
    [InlineData("driving lesson times", "Times for each lesson. We start driving in town.")]
    public void The_words_of_a_phrase_are_found_apart_when_the_phrase_is_nowhere(string question, string text)
    {
        var result = Search(new FakeFiles().Add("scan0012.pdf", text: text).Add("Something else.pdf", text: "A free lesson about birds."), question);

        Assert.Equal("scan0012.pdf", result.Hits[0].Entry.Name);
        Assert.InRange(result.BestFit ?? 0, SearchResult.LowestFit, 1);
    }

    [Fact]
    public void A_phrase_is_not_split_when_it_is_somewhere() =>
        Assert.Equal(["Job description.pdf"], Names(Search(new FakeFiles().Add("Job description.pdf").Add("Description of the house.pdf"), "job description")));

    [Theory]
    [InlineData("the letter I got yesterday", "scan0012.pdf")]
    [InlineData("what was I writing yesterday", "scan0012.pdf")]
    public void Words_that_only_help_do_not_hide_what_is_from_that_day(string question, string name)
    {
        var result = Search(new FakeFiles().Add(name, modified: "2026-11-19").Add("Letter to Ida.docx", modified: "2026-08-20"), question);

        Assert.Equal([name], Names(result));
    }

    // ---- Names ----

    [Theory]
    [InlineData("KontraktNovafikt2026.pdf", "kontrakt novafikt")]
    [InlineData("KontraktNovafikt2026.pdf", "novafikt 2026")]
    [InlineData("kontrakt_novafikt-2026.pdf", "novafikt kontrakt")]
    [InlineData("P3 Rapport.pdf", "p3")]
    [InlineData("p3rapport.pdf", "p3 rapport")]
    [InlineData("HTMLParserNoter.pdf", "parser")]
    [InlineData("uge47.pdf", "uge 47")]
    [InlineData("scan_0012.pdf", "scan 0012")]
    [InlineData("Medarbejder-håndbog.pdf", "medarbejderhåndbogen")]
    [InlineData("Ha\u030Andbog.pdf", "håndbog")] // å as a + ring, from a Mac
    [InlineData("Cykler.pdf", "cykel")]
    [InlineData("Cyklen.pdf", "cykel")]
    [InlineData("Lønsedler.pdf", "lønseddel")]
    [InlineData("Lønseddel.pdf", "lønsedlerne")]
    public void Names_are_found_however_they_are_written(string name, string question) =>
        Assert.Equal([name], Names(Search(new FakeFiles().Add(name).Add("Noget andet.pdf"), question)));

    // A download or an old program may lose or change æ, ø and å in a name. It is still the same word.
    [Theory]
    [InlineData("Medarbejderhndbog.pdf")]
    [InlineData("medarbejderhndbogen_2026.pdf")]
    [InlineData("Novafikt Medarbejderhndbog v2.pdf")]
    [InlineData("Medarbejderh_ndbog.pdf")]
    [InlineData("Medarbejderh-ndbog.pdf")]
    [InlineData("Medarbejderh ndbog.pdf")]
    [InlineData("Medarbejderhandbog.pdf")]
    [InlineData("Medarbejderhaandbog.pdf")]
    [InlineData("Medarbejderhondbog.pdf")]
    [InlineData("Medarbejderh\uFFFDndbog.pdf")]
    [InlineData("MedarbejderhÃ¥ndbog.pdf")]
    [InlineData("Medarbejderha\u030Andbog.pdf")]
    [InlineData("Medarbejderh%C3%A5ndbog.pdf")]
    [InlineData("Medarbejderh%E5ndbog.pdf")]
    [InlineData("Medarbejderh†ndbog.pdf")]
    public void A_name_that_has_lost_its_danish_letters_is_still_that_name(string name)
    {
        var files = new FakeFiles()
            .Add("Ansættelseskontrakt.pdf", "2026-11-18", "Medarbejderen skal læse medarbejderhåndbogen. Medarbejderhåndbogen gælder for alle medarbejdere.")
            .Add("Håndbog i sejlads.pdf")
            .Add("Medarbejdere.xlsx", "2026-11-19")
            .Add(name, "2024-02-01");

        foreach (var question in (string[])["find medarbejderhåndbogen", "medarbejderhåndbog", "medarbejderhaandbogen", "medarbejderhåndbogen fra novafikt"])
        {
            var hits = Search(files, question).Hits;

            Assert.Equal(name, hits[0].Entry.Name);
            Assert.True(question.Contains("novafikt", StringComparison.Ordinal) || hits[0].Fit > 0.8, $"{question}: {hits[0].Fit}");
            Assert.StartsWith("Navnet passer", hits[0].Reason, StringComparison.Ordinal);
            Assert.NotEmpty(hits[0].NameHighlights);
        }
    }

    [Theory]
    [InlineData("årsopgørelse 2024", "rsopgrelse 2024.pdf")]
    [InlineData("årsopgørelse 2024", "%C3%85rsopg%C3%B8relse_2024.pdf")]
    [InlineData("lønseddel", "L_nseddel_marts.pdf")]
    [InlineData("lønsedler", "Lnseddel 03.pdf")]
    [InlineData("ansøgning", "Ansogning.docx")]
    [InlineData("fødselsattest", "FÃ¸dselsattest.pdf")]
    [InlineData("løn", "LÃ¸n.xlsx")]
    [InlineData("møde", "MÃ¸de med banken.docx")]
    [InlineData("mødenoter", "M?denoter.docx")]
    [InlineData("håndbog", "Novafikt Medarbejderhndbog.pdf")]
    public void Lost_letters_are_found_in_any_long_word_and_broken_ones_in_any(string question, string name)
    {
        var files = new FakeFiles().Add("Noter.docx", text: question).Add("Skema.xlsx").Add("Billede.png").Add(name);

        Assert.Equal(name, Names(Search(files, question))[0]);
    }

    [Theory]
    [InlineData("løn", "ln.exe")]
    [InlineData("møde", "mode.css")]
    [InlineData("påske", "p ske.txt")]
    public void Short_words_must_have_their_letters(string question, string name) =>
        Assert.Empty(Search(new FakeFiles().Add(name).Add("Andet.pdf"), question).Hits);

    [Fact]
    public void The_name_with_its_letters_comes_before_the_one_without()
    {
        var files = new FakeFiles().Add("Personalehndbog.pdf").Add("Medarbejderhndbog.pdf").Add("Medarbejderhåndbog.pdf").Add("Andet.pdf");

        Assert.Equal(["Medarbejderhåndbog.pdf", "Medarbejderhndbog.pdf", "Personalehndbog.pdf"], Names(Search(files, "find medarbejderhåndbogen")));
    }

    [Fact]
    public void A_folder_may_have_lost_its_letters_too()
    {
        var files = new FakeFiles().Add("Forsikringspolicer").Add("Årsopgrelser").Add(@"Årsopgrelser\2024.pdf").Add("Andet.pdf");

        Assert.Equal(["Årsopgrelser", "2024.pdf"], Names(Search(files, "årsopgørelser")).Order(StringComparer.Ordinal).Reverse());
    }

    /// <summary>A job search as it looks on a real computer: every application lies together with the advert it answers.</summary>
    private static FakeFiles JobSearch()
    {
        var files = new FakeFiles()
            .Add(@"Job\Ansøgning_Alma_Studenterstudievejleder_Nordby.pdf", "2026-10-01", "Kære ansættelsesudvalg. Jeg søger jobbet som studenterstudievejleder, fordi jeg gerne vil hjælpe andre studerende.")
            .Add(@"Job\Jobopslag Studievejleder Nordby.pdf", "2026-10-02", "Studievejleder søges. Send din ansøgning og dit cv senest den 1. november. Som studievejleder skal du vejlede studerende. Ansøgningen sendes digitalt.")
            .Add(@"Job\Jobopslag Studievejleder Sydby.docx", "2026-11-10", "Vi søger en studievejleder. Din ansøgning skal vedlægges eksamensudskrift. Jobbet som studievejleder er på 15 timer.")
            .Add(@"Job\CV_Alma_Studievejleder.pdf", "2026-10-01", "Alma. Erfaring som mentor.");
        for (var i = 0; i < 30; i++)
        {
            // So many that "ansøgning" is a common word and says little about which file it is.
            files.Add($@"Job\Ansøgning_Alma_Firma{i}.pdf", "2026-09-01", "Jeg søger jobbet hos jer.")
                .Add($@"Job\Jobopslag Firma{i}.pdf", "2026-09-01", "Send din ansøgning til os.");
        }

        for (var i = 1; i <= 60; i++)
        {
            files.Add($@"Studie\Forelæsning {i}.pdf", "2026-05-01", "Noter fra forelæsningen.");
        }

        return files;
    }

    [Theory]
    [InlineData("ansøgning til studievejleder")]
    [InlineData("find min ansøgning som studievejleder")]
    [InlineData("studievejleder ansøgning")]
    [InlineData("ansøgningen til jobbet som studievejleder")]
    public void The_word_that_was_written_beats_a_related_one(string question) =>
        Assert.Equal("Ansøgning_Alma_Studenterstudievejleder_Nordby.pdf", Names(Search(JobSearch(), question))[0]);

    [Fact]
    public void The_related_word_is_found_when_that_is_what_was_written() =>
        Assert.StartsWith("Jobopslag Studievejleder", Names(Search(JobSearch(), "jobopslag studievejleder"))[0], StringComparison.Ordinal);

    [Fact]
    public void Extension_is_not_part_of_the_name() =>
        Assert.Equal(["Pdf guide.docx"], Names(Search(new FakeFiles().Add("Ferie.pdf").Add("Pdf guide.docx"), "\"pdf\"")));

    [Fact]
    public void Exact_word_then_start_then_compound_then_text()
    {
        var files = new FakeFiles()
            .Add("a.pdf", text: "Her står ordet kontrakt.")
            .Add("Lejekontrakt.pdf")
            .Add("Kontraktforslag.pdf")
            .Add("Kontrakt.pdf");

        Assert.Equal(["Kontrakt.pdf", "Kontraktforslag.pdf", "Lejekontrakt.pdf", "a.pdf"], Names(Search(files, "kontrakt")));
    }

    [Fact]
    public void Typed_word_beats_its_synonym()
    {
        var files = new FakeFiles().Add("Invoice.pdf").Add("Faktura.pdf");

        Assert.Equal(["Faktura.pdf", "Invoice.pdf"], Names(Search(files, "faktura")));
        Assert.Equal(["Invoice.pdf", "Faktura.pdf"], Names(Search(files, "invoice")));
    }

    // ---- Typing mistakes ----

    [Theory]
    [InlineData("kontarkt")]
    [InlineData("kontrat")]
    [InlineData("kontrrakt")]
    public void A_typing_mistake_is_forgiven(string question) =>
        Assert.Equal(["Kontrakt.pdf"], Names(Search(new FakeFiles().Add("Kontrakt.pdf").Add("Ferie.pdf"), question)));

    [Fact]
    public void A_typing_mistake_still_leads_to_the_synonyms() =>
        Assert.Equal(["Ansættelsesaftale.pdf"], Names(Search(new FakeFiles().Add("Ansættelsesaftale.pdf").Add("Ferie.pdf"), "kontarkt")));

    [Fact]
    public void Mistakes_are_only_considered_when_nothing_matches_as_written()
    {
        var files = new FakeFiles().Add("Lissabon.pdf").Add("Lisabon.pdf");

        Assert.Equal(["Lisabon.pdf"], Names(Search(files, "lisabon")));
    }

    [Theory]
    [InlineData("pasx")] // too short to guess
    [InlineData("kontakt")] // a real word that is not there
    public void No_guessing_when_it_would_be_wild(string question) =>
        Assert.Empty(Search(new FakeFiles().Add("Pas.pdf").Add("Kontrakt.pdf"), question).Hits);

    // ---- Several words ----

    [Fact]
    public void Owners_contract_is_found_under_another_name()
    {
        var files = new FakeFiles()
            .Add(@"Job\Novafikt\Ansøgning Novafikt.pdf")
            .Add(@"Job\Novafikt\Ansættelsesaftale underskrevet.pdf")
            .Add(@"Job\Café\Kontrakt tjener.pdf")
            .Add(@"Bolig\Lejekontrakt.pdf");

        Assert.Equal("Ansættelsesaftale underskrevet.pdf", Names(Search(files, "find min kontrakt fra novafikt"))[0]);
    }

    [Fact]
    public void Owners_handbook_is_found_in_english()
    {
        var files = new FakeFiles()
            .Add(@"Job\Employee_Handbook_2026.pdf")
            .Add(@"Job\Håndbog i keramik.pdf")
            .Add(@"Job\Medarbejdere.xlsx");

        Assert.Equal("Employee_Handbook_2026.pdf", Names(Search(files, "find medarbejderhåndbogen"))[0]);
    }

    [Fact]
    public void Files_with_everything_come_before_files_with_a_part()
    {
        var files = new FakeFiles()
            .Add("Kontrakt.pdf")
            .Add("Novafikt.pdf")
            .Add("scan_01.pdf", text: "En kontrakt, skrevet i en lang tekst. Firmaet hedder Novafikt.");

        Assert.Equal("scan_01.pdf", Names(Search(files, "kontrakt novafikt"))[0]);
    }

    [Fact]
    public void Files_with_a_part_are_shown_when_none_has_everything()
    {
        var names = Names(Search(new FakeFiles().Add("Kontrakt.pdf").Add("Novafikt.pdf").Add("Ferie.pdf"), "kontrakt novafikt"));

        Assert.Equal(["Kontrakt.pdf", "Novafikt.pdf"], names.Order());
    }

    [Fact]
    public void The_rare_word_counts_more_than_the_common_one()
    {
        var files = new FakeFiles();
        for (var i = 0; i < 20; i++)
        {
            files.Add($"Kontrakt {(char)('a' + i)}.pdf");
        }

        files.Add("Novafikt.pdf");

        Assert.Equal("Novafikt.pdf", Names(Search(files, "kontrakt novafikt"))[0]);
    }

    [Fact]
    public void A_word_that_is_nowhere_does_not_spoil_the_rest() =>
        Assert.Equal(["Kontrakt.pdf"], Names(Search(new FakeFiles().Add("Kontrakt.pdf").Add("Ferie.pdf"), "kontrakt zebrafinke")));

    [Fact]
    public void A_numbered_thing_is_found_by_its_number()
    {
        var files = new FakeFiles()
            .Add(@"Studie\3. semester\Rapport.pdf")
            .Add(@"Studie\4. semester\Rapport endelig.pdf")
            .Add(@"Studie\4. semester\Noter uge47.pdf")
            .Add(@"Studie\4. semester\Noter uge 46.pdf");

        Assert.Equal(@"C:\Users\test\Studie\3. semester\Rapport.pdf", Search(files, "endelig rapport fra tredje semester").Hits[0].Entry.Path);
        Assert.Equal("Noter uge47.pdf", Names(Search(files, "noter uge 47"))[0]);
    }

    [Fact]
    public void Quoted_words_must_stand_together()
    {
        var files = new FakeFiles()
            .Add("Rapport om den lange vinter.pdf")
            .Add("Den lange rapport.pdf")
            .Add("a.pdf", text: "Det er den lange rapport fra marts.");

        Assert.Equal(["Den lange rapport.pdf", "a.pdf"], Names(Search(files, "\"den lange rapport\"")));
    }

    // ---- Folder and text ----

    [Fact]
    public void The_folder_counts_and_is_given_as_the_reason()
    {
        var hit = Search(new FakeFiles().Add(@"Job\Novafikt\Velkomst.pdf").Add(@"Job\Andet\Velkomst.pdf"), "novafikt").Hits[0];

        Assert.Equal(@"C:\Users\test\Job\Novafikt\Velkomst.pdf", hit.Entry.Path);
        Assert.Equal("Ligger i mappen Novafikt", hit.Reason);
        Assert.Empty(hit.NameHighlights);
    }

    [Fact]
    public void Text_is_found_with_a_snippet_and_a_reason()
    {
        const string text = "Første linje handler om noget andet.\r\n\r\nLejemålet på Kvistgade\tbegynder den 1. september, og depositum er tre måneders leje.";
        var hit = Search(new FakeFiles().Add("document(3).pdf", text: text).Add("document(4).pdf", text: "Ingenting"), "kvistgade depositum").Hits[0];

        Assert.Equal("document(3).pdf", hit.Entry.Name);
        Assert.Equal("Står inde i filen", hit.Reason);
        Assert.NotNull(hit.Snippet);
        Assert.DoesNotContain('\n', hit.Snippet);
        Assert.DoesNotContain('\t', hit.Snippet);
        Assert.Equal(["Kvistgade", "depositum"], Marked(hit.Snippet, hit.SnippetHighlights));
    }

    [Fact]
    public void Snippet_is_short_and_from_the_best_place()
    {
        var filler = string.Join(' ', Enumerable.Repeat("Intet særligt står i denne sætning.", 200));
        var text = $"Depositum nævnes her. {filler} Depositum for lejemålet på Kvistgade er 11.700 kr. {filler}";
        var hit = Search(new FakeFiles().Add("a.pdf", text: text), "depositum kvistgade").Hits[0];

        Assert.InRange(hit.Snippet!.Length, 60, 225);
        Assert.Contains("Depositum for lejemålet på Kvistgade", hit.Snippet, StringComparison.Ordinal);
        Assert.StartsWith("…", hit.Snippet, StringComparison.Ordinal);
        Assert.EndsWith("…", hit.Snippet, StringComparison.Ordinal);
    }

    [Fact]
    public void Highlights_point_into_the_original_name()
    {
        var files = new FakeFiles().Add("Ansættelsesaftale_NovafiktKØBENHAVN (underskrevet).pdf");
        var hit = Search(files, "ansættelsesaftale københavn").Hits[0];

        Assert.Equal(["Ansættelsesaftale", "KØBENHAVN"], Marked(hit.Entry.Name, hit.NameHighlights));
        Assert.Equal("Navnet passer", hit.Reason);
    }

    [Theory]
    [InlineData("Lejekontrakt.pdf", "kontrakt", "kontrakt")]
    [InlineData("Kontrakterne.pdf", "kontrakt", "Kontrakterne")]
    [InlineData("Kontrakt.pdf", "kontarkt", "Kontrakt")]
    public void Highlights_cover_the_part_that_matched(string name, string question, string marked)
    {
        var hit = Search(new FakeFiles().Add(name), question).Hits[0];

        Assert.Equal([marked], Marked(hit.Entry.Name, hit.NameHighlights));
    }

    // ---- Small signals ----

    [Fact]
    public void Newer_is_a_little_better()
    {
        var files = new FakeFiles().Add("Budget a.xlsx", "2023-01-01").Add("Budget b.xlsx", "2026-11-01").Add("Budget c.xlsx", "2025-01-01");

        Assert.Equal(["Budget b.xlsx", "Budget c.xlsx", "Budget a.xlsx"], Names(Search(files, "budget")));
    }

    [Fact]
    public void Newer_does_not_beat_a_better_name() =>
        Assert.Equal("Budget.xlsx", Names(Search(new FakeFiles().Add("Madbudget.xlsx", "2026-11-19").Add("Budget.xlsx", "2020-01-01"), "budget"))[0]);

    [Fact]
    public void Documents_come_before_code_with_the_same_words()
    {
        var files = new FakeFiles()
            .Add(@"GitHub\klub\pom.xml")
            .Add(@"GitHub\klub\src\main\Contract.java", "2026-11-19")
            .Add(@"GitHub\klub\node_modules\contract\contract.js", "2026-11-19")
            .Add(@"Dokumenter\Kontrakt med klubben.pdf", "2024-01-01");

        Assert.Equal(["Kontrakt med klubben.pdf", "Contract.java", "contract.js"], Names(Search(files, "kontrakt")).Where(name => name != "contract"));
    }

    [Fact]
    public void Code_is_not_held_back_when_code_is_asked_for()
    {
        var files = new FakeFiles()
            .Add(@"GitHub\klub\src\Contract.java")
            .Add(@"Dokumenter\Kontrakt.pdf");

        Assert.Equal(["Contract.java"], Names(Search(files, "java-filer med kontrakt")));
    }

    [Theory]
    [InlineData("Kontrakt (1).pdf")]
    [InlineData("Kontrakt - Kopi.pdf")]
    [InlineData("Kontrakt - Copy (2).pdf")]
    [InlineData("Kopi af Kontrakt.pdf")]
    public void A_copy_comes_just_below_the_original(string copy)
    {
        var files = new FakeFiles().Add(copy, "2026-11-19").Add("Kontrakt.pdf", "2026-01-01").Add("Lejekontrakt.pdf", "2026-11-19");

        Assert.Equal(["Kontrakt.pdf", copy, "Lejekontrakt.pdf"], Names(Search(files, "kontrakt")));
    }

    [Fact]
    public void A_copy_in_name_only_is_judged_on_its_own_text()
    {
        var files = new FakeFiles()
            .Add("document.pdf", text: "Menukort for en café.")
            .Add("document(3).pdf", text: "Lejeaftale for et værelse på Kvistgade.");

        Assert.Equal(["document(3).pdf"], Names(Search(files, "kvistgade")));
    }

    // ---- Filters ----

    [Fact]
    public void Kinds_and_extensions_leave_the_others_out()
    {
        var files = new FakeFiles().Add("Budget.pdf").Add("Budget.xlsx").Add("Budget.docx").Add("Budget");

        Assert.Equal(["Budget.pdf"], Names(Search(files, "budget pdf")));
        Assert.Equal(["Budget.docx"], Names(Search(files, "budget word")));
        Assert.Equal(["Budget"], Names(Search(files, "mappen budget")));
    }

    [Fact]
    public void Filters_work_alone_with_the_newest_first()
    {
        var files = new FakeFiles()
            .Add("a.pdf", "2026-11-19T08:00")
            .Add("b.pdf", "2026-11-19T12:00")
            .Add("c.docx", "2026-11-19T12:00")
            .Add("d.pdf", "2026-11-18T12:00")
            .Add("e.pdf", "2026-11-19T23:30"); // half past midnight on the 20th in Copenhagen

        Assert.Equal(["b.pdf", "a.pdf"], Names(Search(files, "pdf fra i går")));
    }

    [Fact]
    public void A_file_that_came_yesterday_counts_even_when_it_was_changed_long_ago()
    {
        var files = new FakeFiles().Add("a.pdf", "2020-01-01", created: "2026-11-19T10:00").Add("b.pdf", "2020-01-01");

        Assert.Equal(["a.pdf"], Names(Search(files, "pdf fra i går")));
    }

    [Fact]
    public void Folders_do_not_answer_a_question_about_time_or_size()
    {
        var files = new FakeFiles().Add("Job", "2026-11-19T10:00").Add(@"Job\a.pdf", "2026-11-19T10:00");

        Assert.Equal(["a.pdf"], Names(Search(files, "filer fra i går")));
        Assert.Equal(["a.pdf"], Names(Search(files, "største filer")));
    }

    [Fact]
    public void Largest_in_a_folder()
    {
        var files = new FakeFiles()
            .Add(@"Downloads\lille.zip", size: 10)
            .Add(@"Downloads\stor.iso", size: 5000)
            .Add(@"Downloads\under\mellem.zip", size: 500)
            .Add(@"Andet\kæmpe.iso", size: 90000);

        Assert.Equal(["stor.iso", "mellem.zip", "lille.zip"], Names(Search(files, "største filer i downloads")));
    }

    [Theory]
    [InlineData("zip", "a.zip|b.rar")]
    [InlineData("største zip-fil", "b.rar|a.zip")]
    [InlineData("iso", "c.iso")]
    public void A_disk_image_is_not_a_zip_file(string question, string names)
    {
        var files = new FakeFiles().Add("a.zip", "2026-01-01").Add("b.rar", "2025-01-01", size: 5000).Add("c.iso", size: 90000);

        Assert.Equal(names.Split('|'), Names(Search(files, question)));
    }

    /// <summary>A computer with the folders people ask for: some named after what is in them, some not.</summary>
    private static FakeFiles Folders()
    {
        var files = new FakeFiles()
            .Add("Studie").Add(@"Studie\\P3").Add(@"Studie\\P3\\P3 rapport.docx").Add(@"Studie\\P3\\Projektplan.xlsx").Add(@"Studie\\Karakterer.pdf")
            .Add("Løn").Add(@"Løn\\2026-09.pdf", text: "Lønseddel for september").Add(@"Løn\\2026-10.pdf", text: "Lønseddel for oktober")
            .Add("Spejder").Add(@"Spejder\\Sange.pdf")
            .Add("Bank og skat").Add(@"Bank og skat\\Årsopgørelse.pdf")
            .Add("Diverse").Add(@"Diverse\\Lejekontrakt.pdf").Add(@"Diverse\\Husorden.pdf").Add(@"Diverse\\Husleje 2026.pdf").Add(@"Diverse\\Indflytningsrapport.pdf")
            .Add("Rod").Add(@"Rod\\Lejekontrakt kopi.pdf").Add(@"Rod\\Sang.mp3").Add(@"Rod\\Kort.png").Add(@"Rod\\Liste.txt").Add(@"Rod\\Tegning.pdf")
            .Add("Opskrifter").Add(@"Opskrifter\\Suppe.docx").Add(@"Opskrifter\\Lasagne.docx").Add("opskrift på boller.pdf", "2026-11-19")
            .Add("GitHub").Add(@"GitHub\\bogklub-web").Add(@"GitHub\\bogklub-web\\package.json").Add(@"GitHub\\bogklub-web\\README.md", text: "Et projekt om en bogklub")
            .Add(@"GitHub\\bogklub-web\\src").Add(@"GitHub\\bogklub-web\\src\\App.jsx").Add(@"GitHub\\bogklub-web\\src\\bogklub.png");
        for (var i = 1; i <= 40; i++)
        {
            files.Add($@"Billeder\\IMG_{i:0000}.jpg", "2026-05-01");
        }

        return files;
    }

    [Theory]
    [InlineData("spejdermappen", "Spejder")]
    [InlineData("åbn min spejder-mappe", "Spejder")]
    [InlineData("skattemappen", "Bank og skat")]
    [InlineData("min studiemappe", "Studie")]
    [InlineData("mappen med mine lønsedler", "Løn")]
    [InlineData("the folder with my payslips", "Løn")]
    [InlineData("mappen med papirer om lejligheden", "Diverse")]
    [InlineData("hvilken mappe ligger lejekontrakten i", "Diverse")]
    [InlineData("hvor ligger mit bogklub projekt", "bogklub-web")]
    [InlineData("mit projekt om en bogklub", "bogklub-web")]
    [InlineData("where is my bogklub repo", "bogklub-web")]
    [InlineData("bogklub appen", "bogklub-web")]
    [InlineData("mit p3 projekt", "P3")]
    [InlineData("hvor er mine opskrifter", "Opskrifter")]
    public void The_folder_that_is_asked_for(string question, string folder) => Assert.Equal(folder, Names(Search(Folders(), question))[0]);

    [Theory]
    [InlineData("rapporten fra p3 projektet", "P3 rapport.docx")]
    [InlineData("projektplan p3", "Projektplan.xlsx")]
    [InlineData("husorden", "Husorden.pdf")]
    [InlineData("hvor er min lejekontrakt", "Lejekontrakt.pdf")]
    [InlineData("karakterer i studiemappen", "Karakterer.pdf")]
    [InlineData("årsopgørelse fra skattemappen", "Årsopgørelse.pdf")]
    public void A_file_is_still_a_file(string question, string file) => Assert.Equal(file, Names(Search(Folders(), question))[0]);

    [Fact]
    public void A_folder_that_is_named_after_something_else_says_why_it_fits() =>
        Assert.Equal("Filerne i mappen passer", Search(Folders(), "mappen med mine lønsedler").Hits[0].Reason);

    [Fact]
    public void A_short_english_word_does_not_begin_a_danish_one()
    {
        var files = new FakeFiles().Add("Billeder").Add("Billet til koncert.pdf").Add("Rente.xlsx").Add("bill_june.pdf").Add("rent.txt");

        Assert.Equal(["bill_june.pdf"], Names(Search(files, "faktura")));
        Assert.Equal(["rent.txt"], Names(Search(files, "husleje")));
    }

    [Fact]
    public void A_short_word_still_begins_its_own_compounds() =>
        Assert.Equal(["Skattekort.pdf"], Names(Search(new FakeFiles().Add("Skattekort.pdf").Add("Andet.pdf"), "tax")));

    [Fact]
    public void Old_leans_towards_the_oldest()
    {
        var files = new FakeFiles().Add("CV 2.docx", "2026-11-01").Add("CV 1.docx", "2024-01-01").Add("CV 3.docx", "2026-11-02").Add("Andet.docx");

        Assert.Equal("CV 1.docx", Names(Search(files, "mit gamle cv"))[0]);
        Assert.Equal("CV 3.docx", Names(Search(files, "mit cv"))[0]);
    }

    [Theory]
    [InlineData("filer jeg har ændret i dag")]
    [InlineData("files i edited today")]
    [InlineData("hvad redigerede jeg i dag")]
    public void What_was_done_to_the_files_is_not_in_their_names(string question)
    {
        var files = new FakeFiles().Add("Brev.docx", "2026-11-20T07:00").Add("Liste.xlsx", "2026-11-20T08:00").Add("Gammel.docx");

        var result = Search(files, question);

        Assert.Equal(["Liste.xlsx", "Brev.docx"], Names(result));
        Assert.Empty(result.Query.Groups);
        Assert.False(result.NothingFits);
    }

    [Fact]
    public void Unless_one_of_them_is_called_so()
    {
        var files = new FakeFiles().Add("cover-foto.png", "2025-01-01").Add("Ferie.jpg", "2026-11-19").Add("Skærm.png", "2026-11-18");

        Assert.Equal("cover-foto.png", Names(Search(files, "cover foto"))[0]);
    }

    [Theory]
    [InlineData("nyeste formelsamling", "Formelsamling.pdf")]
    [InlineData("nyeste lønseddel december", "Lønseddel december 2025.pdf")]
    [InlineData("nyeste lønseddel", "Lønseddel 2026-10.pdf")]
    [InlineData("nyeste kontrakt", "Kontrakt 2.pdf")]
    [InlineData("nyeste medarbejderhåndbog", "Medarbejderhndbog.pdf")]
    public void The_newest_of_what_was_written(string question, string name)
    {
        var files = new FakeFiles()
            .Add("Cheat sheet.pdf", "2026-11-19").Add("Formelsamling.pdf", "2026-02-01")
            .Add("Lønseddel december 2025.pdf", "2025-12-30").Add("Lønseddel 2026-10.pdf", "2026-10-30").Add("Payslip.pdf", "2026-11-10")
            .Add("Kontrakt.pdf", "2024-05-01").Add("Kontrakt 2.pdf", "2026-08-01").Add("Aftale.pdf", "2026-11-18").Add("Kontrakter", "2026-11-19")
            .Add("Medarbejderhndbog.pdf", "2026-01-01").Add("Employee handbook.pdf", "2026-11-01");

        Assert.Equal(name, Names(Search(files, question))[0]);
    }

    [Theory]
    [InlineData("downloads mappen", "Downloads")]
    [InlineData("hvor er min downloads mappe", "Downloads")]
    [InlineData("my downloads folder", "Downloads")]
    [InlineData("mappen dokumenter", "Dokumenter")]
    [InlineData("dokumenter mappen", "Dokumenter")]
    [InlineData("my documents folder", "Dokumenter")]
    [InlineData("skrivebord mappen", "Skrivebord")]
    [InlineData("the desktop folder", "Skrivebord")]
    [InlineData("indholdet af mappen løn", "Lønseddel.pdf")]
    [InlineData("contents of the løn folder", "Lønseddel.pdf")]
    [InlineData("mapper i downloads", "Hentet")]
    public void A_well_known_folder_can_be_the_answer_itself(string question, string name)
    {
        var files = new FakeFiles()
            .Add("Andet").Add("Downloads").Add("Dokumenter").Add("Skrivebord").Add(@"Downloads\Hentet").Add(@"Dokumenter\Løn")
            .Add(@"Dokumenter\Løn\Lønseddel.pdf").Add(@"Downloads\brev.pdf").Add(@"Downloads\document.pdf").Add(@"Downloads\Desktop 2.png");

        Assert.Equal(name, Names(Search(files, question))[0]);
    }

    [Theory]
    [InlineData("mine spejderting")]
    [InlineData("spejdersager")]
    public void Things_on_something_are_whatever_is_about_it(string question)
    {
        var files = new FakeFiles().Add("Spejder").Add(@"Spejder\Sangbog.pdf").Add("Andet.pdf");

        Assert.Equal(["Spejder", "Sangbog.pdf"], Names(Search(files, question)));
    }

    [Theory]
    [InlineData("nyeste version af min rapport", "Rapport.docx")]
    [InlineData("den sidste nye udgave af rapporten", "Rapport.docx")]
    [InlineData("latest version of the report", "Rapport.docx")]
    [InlineData("rapport version 2", "Rapport version 2.docx")]
    public void The_newest_version_need_not_be_called_a_version(string question, string name)
    {
        var files = new FakeFiles().Add("Rapport version 2.docx", "2026-05-01").Add("Rapport.docx", "2026-11-01").Add("Version.txt", "2026-11-19");

        Assert.Equal(name, Names(Search(files, question))[0]);
    }

    [Theory]
    [InlineData("find min kontrakt fra nordlys", "Kontrakt_fra_Nordlys.pdf", "Nordlys_kontrakt_og_politikker.pdf")]
    [InlineData("nordlys kontrakt", "Kontrakt_fra_Nordlys.pdf", "Nordlys_kontrakt_og_politikker.pdf")]
    [InlineData("find min kontrakt fra nordlys", "Kontrakt Bageriet Nordlys.pdf", "Nordlys kontrakt og regler.pdf")] // as many words beside, but in the order it was asked
    [InlineData("rapport om vindmøller", "Rapport vindmøller.pdf", "Vindmøller rapport bilag figurer.pdf")]
    [InlineData("budget ferie", "Ferie budget.xlsx", "Budget og plan til ferie i Italien.xlsx")]
    public void With_all_the_words_in_both_the_name_with_least_beside_wins(string question, string name, string other)
    {
        var files = new FakeFiles().Add(name, "2025-03-01").Add(other, "2026-11-19", "Kontrakt med Nordlys om vindmøller, ferie, rapport og budget.").Add("Nordlys.pdf").Add("Kontrakt.pdf");

        Assert.Equal([name, other], Names(Search(files, question))[..2]);
    }

    [Fact]
    public void With_names_equally_good_the_newest_still_wins()
    {
        var files = new FakeFiles().Add("Kontrakt Nordlys 1.pdf", "2025-03-01").Add("Kontrakt Nordlys 2.pdf", "2026-11-19");

        Assert.Equal("Kontrakt Nordlys 2.pdf", Names(Search(files, "min kontrakt fra nordlys"))[0]);
    }

    [Theory]
    [InlineData("find min pilotlicens", "Pilot - SQL og data.pdf", true)]
    [InlineData("jagtbevis", "Jagt i Sverige.docx", true)]
    [InlineData("telefonkontrakt", "Telefon.txt", true)]
    [InlineData("hundeforsikring", "Hunden Bella.jpg", true)]
    [InlineData("pilotlicens", "Licens til pilot.pdf", false)]
    [InlineData("pilotlicens", "Pilotlicens.pdf", false)]
    [InlineData("pensionsaftale", "Pensionsordning.pdf", false)] // an aftale can be called anything
    [InlineData("skoleplan", "Skole 2026.pdf", false)]
    [InlineData("aftalen med cykelbutikken", "Samarbejdsaftale Fjordby Cykler.pdf", false)]
    public void The_first_half_of_a_word_is_not_the_whole_answer(string question, string name, bool isUnsure)
    {
        var result = Search(new FakeFiles().Add(name).Add("Andet.pdf"), question);

        Assert.Equal(name, Names(result)[0]);
        Assert.Equal(isUnsure, result.NothingFits);
    }

    [Theory]
    [InlineData("mappen med billeder fra sommerferien", "Sommerferie 2026")]
    [InlineData("billeder fra sommeren", "a.jpg")]
    [InlineData("mappen fra sommeren 2024", "Sommerferie 2024")]
    [InlineData("the folder with pictures from christmas", "Jul 2025")]
    [InlineData("billeder fra julen", "b.jpg")]
    [InlineData("mappen fra påskeferien", "Påske i Skagen")]
    public void A_folder_called_after_the_season_is_from_it_whenever_it_was_changed(string question, string name)
    {
        var files = new FakeFiles()
            .Add("Billeder", "2026-11-01").Add(@"Billeder\Sommerferie 2026", "2026-10-02").Add(@"Billeder\Sommerferie 2024", "2024-10-02")
            .Add(@"Billeder\Hunden", "2026-08-20").Add(@"Billeder\Jul 2025", "2026-02-01").Add(@"Billeder\Juli", "2025-12-28").Add(@"Billeder\Påske i Skagen", "2026-05-20")
            .Add(@"Billeder\Sommerferie 2026\a.jpg", "2026-10-02").Add(@"Billeder\Hunden\hund.jpg", "2026-08-20").Add(@"Billeder\Jul 2025\b.jpg", "2026-02-01")
            .Add(@"Billeder\Juli\c.jpg", "2025-12-28").Add(@"Billeder\Sommerferie 2024\d.jpg", "2024-10-02").Add(@"Billeder\Påske i Skagen\e.jpg", "2026-05-20");

        Assert.Equal(name, Names(Search(files, question))[0]);
    }

    [Theory]
    [InlineData("vandmålerne")]
    [InlineData("vandmålren")]
    [InlineData("find noget om vandmåelren")]
    public void A_misspelled_word_that_is_only_in_a_text_is_found(string question)
    {
        var files = new FakeFiles().Add("dokument (4).pdf", text: "Aflæs vandmåleren den første i måneden").Add("dokument (5).pdf", text: "Noget om vandkunst");

        var result = Search(files, question);

        Assert.Equal("dokument (4).pdf", Names(result)[0]);
    }

    [Fact]
    public void A_text_with_a_longer_word_that_begins_the_same_does_not_make_the_spelling_right()
    {
        // "gemni" for the folder "gemini test" found only old texts with a longer word in them, and never the folder.
        var files = new FakeFiles().Add("gemini test").Add("log.txt", text: "gemnitest12 ok").Add("noter.txt", text: "test test test");

        Assert.Equal("gemini test", Names(Search(files, "gemni test"))[0]);
        Assert.Equal("gemini test", Names(Search(files, "gemni"))[0]);
    }

    [Fact]
    public void A_word_that_is_whole_in_a_text_is_spelled_right()
    {
        var files = new FakeFiles().Add("Hansen.pdf").Add("noter.txt", text: "Mødet med Hansen og Hansens hund, og med Jansen");

        Assert.Equal(["noter.txt"], Names(Search(files, "jansen")));
    }

    [Fact]
    public void A_corrected_word_is_always_below_one_that_was_spelled_like_that()
    {
        var files = new FakeFiles().Add("a.pdf", "2026-11-19", "Vandmåleren, vandmåleren, vandmåleren").Add("b.pdf", "2020-01-01", "Lang tekst om alt muligt andet, og så om vandmålerne et sted til sidst");

        Assert.Equal("b.pdf", Names(Search(files, "vandmålerne"))[0]);
    }

    [Theory]
    [InlineData("kode")] // "kone" is one letter away, but so is every other word of four letters
    [InlineData("xy12345")]
    public void Short_words_and_numbers_are_not_corrected_from_the_texts(string question) =>
        Assert.Empty(Search(new FakeFiles().Add("a.pdf", text: "Min kone har xy12346"), question).Hits);

    [Fact]
    public void A_name_that_says_the_month_is_better_than_a_plan_that_mentions_it()
    {
        var files = new FakeFiles()
            .Add("Eksamensplan.pdf", "2026-09-01", "Efteråret 2026. Computerarkitektur 8. januar. Statistik 14. januar.")
            .Add("Eksamen DBS januar 2026.pdf", "2026-01-20").Add("Noter.docx", "2026-01-21");

        Assert.Equal("Eksamen DBS januar 2026.pdf", Names(Search(files, "eksamen januar"))[0]);
    }

    [Fact]
    public void A_file_with_the_name_from_another_time_is_shown_when_nothing_else_fits_but_not_as_sure()
    {
        var files = new FakeFiles().Add("P1 procesanalyse.pdf", "2024-12-19").Add("file.pdf", "2025-12-10", "Resultat af synsprøven");

        var result = Search(files, "procesanalyse fra december");

        Assert.Equal("P1 procesanalyse.pdf", Names(result)[0]);
        Assert.True(result.NothingFits);

        files.Add("Procesanalyse uge 50.docx", "2025-12-12");
        Assert.Equal(["Procesanalyse uge 50.docx", "file.pdf"], Names(Search(files, "procesanalyse fra december")));
    }

    [Theory]
    [InlineData("mappen med papirer om min lejlighed", "Bolig")]
    [InlineData("mappen med billeder til menukortet", "Solsort menukort")]
    [InlineData("mappen med idas papirer", "Ida")]
    [InlineData("folder with pictures for the menu", "Solsort menukort")]
    [InlineData("mappen papirer", "Papirer")]
    [InlineData("mappen med skærmbilleder", "Skærmbilleder")]
    public void What_a_folder_is_about_counts_more_than_that_it_has_papers_in_it(string question, string name)
    {
        var files = new FakeFiles().Add("Papirer").Add("Bolig").Add("Solsort menukort").Add("Skærmbilleder").Add("Ida").Add("Billeder")
            .Add(@"Papirer\Pas.pdf").Add(@"Bolig\Lejekontrakt.pdf").Add(@"Solsort menukort\ret 1.jpg").Add(@"Skærmbilleder\Skærmbillede 1.png").Add(@"Ida\Skema.pdf").Add(@"Billeder\a.jpg");

        Assert.Equal(name, Names(Search(files, question))[0]);
    }

    [Theory]
    [InlineData("mit java projekt", "kortspil")]
    [InlineData("my python project", "vejrdata")]
    public void A_project_is_known_by_the_language_it_is_written_in(string question, string name)
    {
        var files = new FakeFiles().Add("kortspil").Add(@"kortspil\.git").Add(@"kortspil\src").Add(@"kortspil\src\java").Add(@"kortspil\src\java\Spil.java").Add(@"kortspil\src\java\Kort.java").Add(@"kortspil\build.gradle")
            .Add("vejrdata").Add(@"vejrdata\.git").Add(@"vejrdata\hent.py").Add(@"vejrdata\vis.py").Add(@"vejrdata\requirements.txt")
            .Add("side").Add(@"side\.git").Add(@"side\index.html").Add(@"side\app.js").Add(@"side\package.json");

        Assert.Equal(name, Names(Search(files, question))[0]);
    }

    private static FakeFiles Sizes() => new FakeFiles()
        .Add("Film").Add("Papirer").Add("Papirer\\Gamle").Add("Tom mappe")
        .Add(@"Film\ferie.mp4", size: 3L << 30)
        .Add(@"Film\fest.mov", size: 700 << 20)
        .Add(@"Papirer\bog.pdf", size: 30 << 20)
        .Add(@"Papirer\Gamle\brev.pdf", size: 40 << 10)
        .Add(@"Papirer\tom.txt", size: 0);

    [Theory]
    [InlineData("filer over 1 gb", "ferie.mp4")]
    [InlineData("filer over 500 mb", "ferie.mp4|fest.mov")]
    [InlineData("hvad fylder mest på computeren", "ferie.mp4|fest.mov|bog.pdf|brev.pdf|tom.txt")]
    [InlineData("pdf'er under 1 mb", "brev.pdf")]
    [InlineData("små pdf'er", "brev.pdf|bog.pdf")]
    [InlineData("tomme filer", "tom.txt")]
    [InlineData("tomme mapper", "Tom mappe")]
    [InlineData("hvilken mappe fylder mest", "Film|Papirer|Gamle|Tom mappe")]
    [InlineData("mapper over 1 gb", "Film")]
    [InlineData("filer mellem 10 og 100 mb", "bog.pdf")]
    public void Size_in_words(string question, string names) => Assert.Equal(names.Split('|'), Names(Search(Sizes(), question)));

    [Theory]
    [InlineData("filer over 500 mb", "Fylder 3 GB")]
    [InlineData("hvilken mappe fylder mest", "Fylder 3,7 GB")]
    [InlineData("den mindste pdf", "Fylder 40 KB")]
    [InlineData("tomme mapper", "Mappen er tom")]
    public void The_reason_says_the_size(string question, string reason) => Assert.Equal(reason, Search(Sizes(), question).Hits[0].Reason);

    [Theory]
    [InlineData("pdf i downloads")]
    [InlineData("pdf i overførsler")]
    public void Windows_folders_go_by_their_danish_and_english_names(string question)
    {
        Assert.Equal(["a.pdf"], Names(Search(new FakeFiles().Add(@"Overførsler\a.pdf").Add(@"Andet\b.pdf"), question)));
        Assert.Equal(["a.pdf"], Names(Search(new FakeFiles().Add(@"Downloads\a.pdf").Add(@"Andet\b.pdf"), question)));
    }

    [Fact]
    public void A_folder_by_exactly_that_name_wins_over_longer_names()
    {
        var files = new FakeFiles().Add(@"Studie\P3\a.pdf").Add(@"Studie\P3 gammel\b.pdf").Add(@"Studie\P5\c.pdf");

        Assert.Equal(["a.pdf"], Names(Search(files, "pdf i mappen P3")));
        Assert.Equal(["b.pdf"], Names(Search(files, "pdf i mappen gammel")));
    }

    [Fact]
    public void A_folder_that_does_not_exist_hides_nothing() =>
        Assert.Equal(["Kontrakt.pdf"], Names(Search(new FakeFiles().Add("Kontrakt.pdf"), "kontrakt i mappen Zanzibar")));

    [Fact]
    public void A_path_from_claude_is_understood()
    {
        var files = new FakeFiles().Add(@"Dokumenter\Job\a.pdf").Add(@"Job\b.pdf").Add(@"Dokumenter\c.pdf");
        var query = SearchQuery.Empty with { FolderHint = @"Dokumenter\Job" };

        Assert.Equal(["a.pdf"], Names(new SearchEngine(files.Build()).Search(query, cancellationToken: TestContext.Current.CancellationToken)));
    }

    [Fact]
    public void When_the_filters_leave_nothing_the_words_still_count()
    {
        var result = Search(new FakeFiles().Add("Kontrakt.docx").Add("Ferie.pdf"), "kontrakt pdf");

        Assert.Equal(["Kontrakt.docx"], Names(result));
        Assert.Contains("men ikke", result.Hits[0].Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Newest_is_the_order_among_the_good_matches()
    {
        var files = new FakeFiles()
            .Add("CV 2024.pdf", "2024-01-01")
            .Add("CV 2026.pdf", "2026-01-01")
            .Add("CV 2025.pdf", "2025-01-01")
            .Add("Noter.docx", "2026-11-19", text: "Husk at rette cv.");

        Assert.Equal(["CV 2026.pdf", "CV 2025.pdf", "CV 2024.pdf", "Noter.docx"], Names(Search(files, "nyeste cv")));
        Assert.Equal("CV 2024.pdf", Names(Search(files, "ældste cv"))[0]);
    }

    [Fact]
    public void A_name_that_says_the_period_counts_as_being_from_it()
    {
        var files = new FakeFiles()
            .Add("Lønseddel 2025-12.pdf", "2026-01-02")
            .Add("Lønseddel november 2025.pdf", "2025-12-01T10:00")
            .Add("Lønseddel 2026-01.pdf", "2026-01-30");

        Assert.Equal("Lønseddel 2025-12.pdf", Names(Search(files, "lønseddel fra december"))[0]);
        Assert.DoesNotContain("Lønseddel 2026-01.pdf", Names(Search(files, "lønseddel fra december")));
    }

    [Fact]
    public void A_name_that_says_another_year_comes_after()
    {
        var files = new FakeFiles().Add("Årsopgørelse 2024.pdf", "2025-03-10").Add("Årsopgørelse 2025.pdf", "2026-03-10");

        Assert.Equal(["Årsopgørelse 2025.pdf", "Årsopgørelse 2024.pdf"], Names(Search(files, "årsopgørelse fra 2025")));
    }

    [Fact]
    public void A_bare_year_or_month_ranks_without_hiding()
    {
        var files = new FakeFiles()
            .Add("Eksamen.pdf", "2026-06-01")
            .Add("Eksamen forår.pdf", "2025-06-01")
            .Add("Eksamen 2025.pdf", "2026-06-01")
            .Add("Lønseddel 2026-09.pdf", "2026-10-02")
            .Add("Lønseddel 2026-10.pdf", "2026-11-02");

        Assert.Equal(["Eksamen 2025.pdf", "Eksamen forår.pdf", "Eksamen.pdf"], Names(Search(files, "eksamen 2025"))[..3]);
        Assert.Equal(["Lønseddel 2026-10.pdf", "Lønseddel 2026-09.pdf"], Names(Search(files, "lønseddel oktober"))[..2]);
    }

    // ---- The result ----

    [Fact]
    public void Nothing_asked_gives_nothing() => Assert.Empty(Search(new FakeFiles().Add("a.pdf"), "").Hits);

    [Fact]
    public void Limit_cuts_the_list_but_not_the_count()
    {
        var files = new FakeFiles();
        for (var i = 0; i < 30; i++)
        {
            files.Add($"Kontrakt {i}.pdf");
        }

        var result = Search(files, "kontrakt", limit: 7);

        Assert.Equal(7, result.Hits.Count);
        Assert.Equal(30, result.TotalMatches);
        Assert.True(result.Elapsed > TimeSpan.Zero);
    }

    [Fact]
    public void Scores_fall_and_stay_between_0_and_1()
    {
        var scores = Search(new FakeFiles().Add("Kontrakt.pdf").Add("Lejekontrakt.pdf").Add("Kontrakt med novafikt.pdf"), "kontrakt novafikt")
            .Hits.Select(hit => hit.Score).ToList();

        Assert.Equal(scores.OrderDescending(), scores);
        Assert.All(scores, score => Assert.InRange(score, 0.0001, 1));
    }

    [Fact]
    public void New_files_are_found_after_a_change()
    {
        var before = new FakeFiles().Add("Kontrakt.pdf").Build();
        var engine = new SearchEngine(before);
        var query = Parser.Parse("ferieplan", DateTime.Now);
        Assert.Empty(engine.Search(query, cancellationToken: TestContext.Current.CancellationToken).Hits);

        before.Replace(new FakeFiles().Add("Kontrakt.pdf").Add("Ferieplan.pdf").Build().Snapshot());

        Assert.Equal(["Ferieplan.pdf"], Names(engine.Search(query, cancellationToken: TestContext.Current.CancellationToken)));
    }

    [Fact]
    public void A_file_that_grows_is_seen_with_its_new_size()
    {
        var index = new FakeFiles().Add("a.pdf", size: 10).Add("b.pdf", size: 20).Build();
        var engine = new SearchEngine(index);
        engine.Prepare();
        var query = Parser.Parse("største filer", DateTime.Now);
        Assert.Equal(["b.pdf", "a.pdf"], Names(engine.Search(query, cancellationToken: TestContext.Current.CancellationToken)));

        index.Replace([.. index.Snapshot().Select(file => file.Name == "a.pdf" ? file with { Size = 30 } : file)]);

        Assert.Equal(["a.pdf", "b.pdf"], Names(engine.Search(query, cancellationToken: TestContext.Current.CancellationToken)));
    }

    [Fact]
    public void The_folder_that_holds_everything_says_nothing() =>
        Assert.Empty(Search(new FakeFiles().Add(@"Job\a.pdf").Add(@"Job\b.pdf"), "test").Hits); // the user is called "test"

    [Fact]
    public void The_reason_owns_up_to_a_word_that_is_nowhere()
    {
        var hit = Search(new FakeFiles().Add("Kontrakt.pdf").Add("Noter.docx"), "find min kontrakt fra novafikt").Hits[0];

        Assert.Equal("Kontrakt.pdf", hit.Entry.Name);
        Assert.Equal("Navnet passer, men ikke novafikt", hit.Reason);
    }

    // ---- What counts most ----

    [Theory]
    [InlineData("indbetale kontingent")]
    [InlineData("hvad skal jeg indbetale i kontingent")]
    [InlineData("kontingent jeg indbetalte")]
    public void A_verb_does_not_drown_the_thing(string question)
    {
        var files = new FakeFiles()
            .Add("Klub.pdf", text: "Kontingent for sæsonen er 900 kr.")
            .Add("Indbetale.pdf", text: "Du kan indbetale på kortet.")
            .Add("Noter.txt", text: "Husk at indbetale.");
        for (var i = 0; i < 30; i++)
        {
            files.Add($"Kontingent og andet {i}.txt", text: "Kontingent."); // the verb is much rarer than the thing
        }

        var names = Names(Search(files, question));

        Assert.StartsWith("Kontingent", names[0], StringComparison.Ordinal);
        Assert.DoesNotContain("Indbetale.pdf", names);
        Assert.DoesNotContain("Noter.txt", names);
    }

    [Fact]
    public void A_verb_still_picks_between_files_about_the_same_thing()
    {
        var files = new FakeFiles().Add("Abonnement.pdf").Add("Opsigelse af abonnement.pdf").Add("Abonnement priser.pdf");

        Assert.Equal("Opsigelse af abonnement.pdf", Names(Search(files, "opsige abonnement"))[0]);
    }

    [Fact]
    public void A_verb_alone_is_searched_like_any_word() =>
        Assert.Equal(["Regler.pdf"], Names(Search(new FakeFiles().Add("Regler.pdf", text: "Her må man parkere.").Add("Andet.pdf"), "hvor må jeg parkere")));

    [Fact]
    public void Both_halves_of_a_compound_beat_one_and_the_first_beats_the_last()
    {
        var files = new FakeFiles()
            .Add("Skoleaftale.pdf")
            .Add("Aftale om skolen.pdf")
            .Add("Skolen.pdf")
            .Add("Aftale.pdf");

        Assert.Equal(["Skoleaftale.pdf", "Aftale om skolen.pdf", "Skolen.pdf", "Aftale.pdf"], Names(Search(files, "skoleaftale")));
    }

    [Fact]
    public void The_halves_may_be_in_the_name_the_folder_and_the_text()
    {
        var files = new FakeFiles()
            .Add(@"Skole")
            .Add(@"Andet\Aftale.pdf")
            .Add(@"Skole\Aftale (underskrevet).pdf")
            .Add(@"Andet\Aftale 2.pdf", text: "Aftale med skolen om et forløb.");

        var names = Names(Search(files, "skoleaftale"));

        Assert.Equal("Aftale.pdf", names[^1]);
        Assert.Contains("Aftale (underskrevet).pdf", names[..3]);
        Assert.Contains("Aftale 2.pdf", names[..3]);
    }

    [Fact]
    public void When_the_last_half_is_the_subject_it_counts_more_than_the_first()
    {
        // A "skoleferie" is a holiday. A paper on a school is no answer.
        var files = new FakeFiles().Add("Skole.pdf").Add("Ferie.pdf").Add("Ferie i skolen.pdf");

        Assert.Equal(["Ferie i skolen.pdf", "Ferie.pdf", "Skole.pdf"], Names(Search(files, "skoleferie")));
    }

    [Fact]
    public void One_word_is_not_both_halves()
    {
        // "Regler" is another word for "reglement" and related to "husorden", but a file about anything has rules.
        var files = new FakeFiles().Add("Regler.pdf").Add("Husorden.pdf");

        Assert.Equal(["Husorden.pdf", "Regler.pdf"], Names(Search(files, "husordensreglement")));
    }

    [Fact]
    public void A_year_in_the_question_says_which_month_is_meant()
    {
        var files = new FakeFiles().Add("Kontoudtog januar 2025.pdf", "2025-02-01").Add("Kontoudtog januar.pdf", "2026-02-01").Add("Kontoudtog marts 2025.pdf", "2025-04-01");

        Assert.Equal("Kontoudtog januar 2025.pdf", Names(Search(files, "kontoudtog januar 2025"))[0]);
    }

    [Fact]
    public void The_reason_says_when_only_a_part_of_the_word_fits() =>
        Assert.Equal("Navnet passer delvist", Search(new FakeFiles().Add("Aftale.pdf").Add("Andet.pdf"), "skoleaftale").Hits[0].Reason);

    [Fact]
    public void The_plan_for_the_coming_month_beats_the_one_from_last_year()
    {
        var files = new FakeFiles()
            .Add("Vagter december 2025.xlsx", "2025-11-28", "Vagter i december 2025.")
            .Add("Vagter vinter.xlsx", "2026-11-18", "Vagter i december og januar.")
            .Add("Vagter sommer.xlsx", "2026-05-18", "Vagter i juni og juli.");

        Assert.Equal("Vagter vinter.xlsx", Names(Search(files, "hvilke vagter har jeg i december"))[0]);
        Assert.Equal("Vagter december 2025.xlsx", Names(Search(files, "vagter fra december"))[0]);
    }

    [Theory]
    [InlineData("min klubsamarbejdskontrakt fra k9", "klubsamarbejdskontrakt.pdf")] // a short word that many names have
    [InlineData("klubsamarbejdskontrakt fra foreningen", "klubsamarbejdskontrakt.pdf")] // where it is from may be nowhere in the file
    public void The_whole_word_in_a_name_beats_where_it_is_from_and_a_part_of_the_word(string question, string expected)
    {
        var files = new FakeFiles()
            .Add(@"Diverse\klubsamarbejdskontrakt.pdf")
            .Add(@"K9\K9 kontrakt.pdf", text: "Kontrakt med foreningen.")
            .Add(@"K9\K9 rapport.pdf", text: "Om samarbejdet i foreningen og den kontrakt, vi skrev.")
            .Add(@"K9\K9 kladde.docx", text: "Foreningen, klubben og kontrakten.")
            .Add(@"K9\K9 plan.docx", text: "Samarbejde i foreningen.");

        var result = Search(files, question);

        Assert.Equal(expected, result.Hits[0].Entry.Name);
        Assert.False(result.NothingFits, $"{result.BestFit}");
    }

    [Fact]
    public void A_file_with_the_word_and_where_it_is_from_still_wins()
    {
        var files = new FakeFiles()
            .Add(@"Diverse\samarbejdskontrakt.pdf")
            .Add(@"K9\samarbejdskontrakt 2.pdf")
            .Add(@"K9\K9 rapport.pdf");

        Assert.Equal("samarbejdskontrakt 2.pdf", Names(Search(files, "samarbejdskontrakt fra k9"))[0]);
    }

    [Fact]
    public void A_short_word_still_picks_between_files_with_the_same_ordinary_word()
    {
        var files = new FakeFiles().Add("K8 rapport.pdf").Add("K9 rapport.pdf").Add("Rapport.pdf").Add("K9 plan.pdf");

        Assert.Equal("K9 rapport.pdf", Names(Search(files, "rapporten fra k9"))[0]);
    }

    // ---- How well the best file fits ----

    private static double Fit(FakeFiles files, string question) => Search(files, question).BestFit ?? throw new InvalidOperationException("Not measured.");

    private static FakeFiles Household() => new FakeFiles()
        .Add("Lejekontrakt.pdf", text: "Lejekontrakt for lejligheden på Birkevej. Husleje 4.600 kr.")
        .Add("scan_01.pdf", text: "Kvittering for en støvsuger.")
        .Add("Internet aftale.pdf", text: "Aftale om bredbånd.")
        .Add("Ferie 2026.docx", text: "Pakkeliste til fjeldet.");

    [Theory]
    [InlineData("find min lejekontrakt")]
    [InlineData("husleje på birkevej")]
    [InlineData("kvitteringen for min støvsuger")]
    [InlineData("pakkeliste")]
    [InlineData("hvor er pdf'erne")]
    public void A_file_that_has_what_was_asked_for_fits(string question)
    {
        var result = Search(Household(), question);

        Assert.False(result.NothingFits, $"{result.BestFit}");
    }

    [Theory]
    [InlineData("vielsesattest")] // no hits at all
    [InlineData("kvittering for et fjernsyn")] // a receipt, but not that one
    [InlineData("hundeaftale")] // only the last half
    [InlineData("lejekontrakt for garagen i nykøbing")]
    [InlineData("excel-ark med lejekontrakt")] // not that kind of file
    public void A_file_that_only_has_some_of_it_does_not(string question)
    {
        var result = Search(Household(), question);

        Assert.True(result.NothingFits, $"{result.BestFit}");
    }

    /// <summary>Without a staff handbook, a textbook called "Handbook" is the nearest there is, but no answer.</summary>
    [Theory]
    [InlineData("find medarbejderhåndbogen")]
    [InlineData("employee handbook")]
    [InlineData("klubkontrakten")]
    public void A_loose_part_of_the_word_is_not_an_answer(string question)
    {
        var files = new FakeFiles()
            .Add("The Oxbridge Handbook of Birds.pdf", text: "A handbook for everybody who likes birds.")
            .Add("Håndbog i strik.pdf", text: "Håndbog med opskrifter.")
            .Add("Kontrakt.pdf", text: "Kontrakt om levering.")
            .Add("Noter.pdf", text: "En medarbejder ringede.");

        var result = Search(files, question);

        Assert.True(result.NothingFits, $"{result.BestFit}");
        Assert.All(result.Hits, hit => Assert.True(hit.Fit < SearchResult.LowestFit, $"{hit.Entry.Name} {hit.Fit}"));
    }

    /// <summary>Another insurance is worth showing, but it is not the one for the car.</summary>
    [Fact]
    public void Many_related_words_do_not_make_an_answer()
    {
        var files = new FakeFiles().Add(@"Forsikring\Indboforsikring police.pdf", text: "Policen er en forsikring mod tyveri.");

        var result = Search(files, "bilforsikring");

        Assert.Equal("Indboforsikring police.pdf", result.Hits[0].Entry.Name);
        Assert.True(result.NothingFits, $"{result.BestFit}");
        Assert.StartsWith("Navnet passer delvist", result.Hits[0].Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("elregning", "Måned.pdf", "Elregning for september.")] // only in the text
    [InlineData("medarbejderhåndbogen", "Employee handbook.pdf", null)] // the same in another language
    [InlineData("sortering", "mergesort.pdf", null)] // the last part of the name
    public void The_word_itself_or_one_that_means_the_same_is_an_answer(string question, string name, string? text)
    {
        var files = new FakeFiles().Add(name, text: text).Add("Noter.pdf");

        Assert.False(Search(files, question).NothingFits);
    }

    [Fact]
    public void In_a_text_the_word_itself_beats_a_word_that_looks_like_a_synonym()
    {
        // "Rent" is husleje in English, but "renten" is not.
        var files = new FakeFiles().Add("A.pdf", "2026-11-01", text: "Renten er 4 procent.").Add("B.pdf", "2024-11-01", text: "Husleje 4.600 kr.");

        Assert.Equal("B.pdf", Names(Search(files, "husleje"))[0]);
    }

    [Fact]
    public void Every_hit_says_how_well_it_fits()
    {
        var hits = Search(new FakeFiles().Add("Kontrakt Novafikt.pdf").Add("Kontrakt.pdf"), "kontrakt novafikt").Hits;

        Assert.True(hits[0].Fit > 0.9);
        Assert.True(hits[1].Fit < SearchResult.LowestFit);
    }

    [Fact]
    public void Fit_goes_from_nothing_to_everything()
    {
        Assert.Equal(0, Fit(Household(), "vielsesattest"));
        Assert.InRange(Fit(Household(), "lejekontrakt"), 0.95, 1);
        Assert.True(Fit(Household(), "støvsuger") < Fit(Household(), "lejekontrakt")); // only in the text
    }

    [Fact]
    public void Fit_is_not_measured_when_nothing_was_asked() => Assert.Null(Search(Household(), "").BestFit);

    [Fact]
    public void Can_be_cancelled()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();

        Assert.ThrowsAny<OperationCanceledException>(() =>
            new SearchEngine(new FakeFiles().Add("Kontrakt.pdf").Build()).Search(Parser.Parse("kontrakt", DateTime.Now), 10, source.Token));
    }

    [Fact]
    public void Can_be_used_from_many_threads_while_files_change()
    {
        var index = new FakeFiles().Add("Kontrakt.pdf").Add("Ferie.pdf").Build();
        var other = new FakeFiles().Add("Kontrakt.pdf").Add("Kontrakt to.pdf").Add("Budget.xlsx").Build().Snapshot();
        var first = index.Snapshot();
        var engine = new SearchEngine(index);
        var query = Parser.Parse("kontrakt", DateTime.Now);

        Parallel.For(0, 400, i =>
        {
            if (i % 10 == 0)
            {
                index.Replace(i % 20 == 0 ? other : first);
            }

            Assert.Equal("Kontrakt.pdf", engine.Search(query, 10, CancellationToken.None).Hits[0].Entry.Name);
        });
    }
}
