using Stifinder.Core.Model;
using Stifinder.Core.Text;

namespace Stifinder.Core.Search;

/// <summary>
/// Other words for the same thing, Danish and English. Edit <see cref="List"/> to teach the search a word.
/// </summary>
internal static class Synonyms
{
    private const double SameMeaning = 0.9;
    private const double Related = 0.55;

    /// <summary>
    /// One idea per line. Words before ~ mean the same. Words after ~ are related: they are found from the words
    /// before ~ and lead back to them, but weigh less. A word may be on several lines.
    /// A word that starts with a dot is a file extension.
    /// </summary>
    private const string List = """
        # Work
        kontrakt, contract ~ ansættelseskontrakt, ansættelsesaftale, ansættelsesbevis, employment contract, employment agreement, aftale, agreement, samarbejdsaftale, freelancekontrakt
        ansættelseskontrakt, ansættelsesaftale, ansættelsesbevis, arbejdskontrakt, jobkontrakt, employment contract, employment agreement ~ kontrakt, contract, ansættelse, employment
        aftale, agreement ~ kontrakt, contract, samarbejdsaftale, overenskomst
        medarbejderhåndbog, personalehåndbog, employee handbook, staff handbook, employee manual ~ personalepolitik, håndbog, handbook, personaleguide
        personalepolitik, staff policy ~ medarbejderhåndbog, personalehåndbog, employee handbook
        håndbog, handbook, manual ~ vejledning, guide
        medarbejder, employee, ansat ~ personale, staff
        personale, staff ~ medarbejder, employee
        arbejde, job, work ~ ansættelse, stilling, vagt
        stilling, position, job ~ ansættelse
        opsigelse, resignation, termination ~ opsagt, fratrædelse
        opsigelsesvarsel, notice period ~ opsigelse, varsel
        tavshedspligt, fortrolighed, confidentiality, nda ~ fortrolighedserklæring, tavshedserklæring, fortrolighedsaftale
        fortrolighedserklæring, tavshedserklæring, fortrolighedsaftale, nda ~ fortrolighed, tavshedspligt
        hjemmearbejde, hjemmearbejdsdag, working from home, home office, remote work ~ hjemmefra
        sygdom, sick leave, sygefravær ~ syg, sygemelding
        ferie, holiday, vacation ~ rejse, holidays
        vagtplan, vagtskema, rota, shift plan, work schedule ~ vagt, shift, schedule
        vagt, shift ~ vagtplan, schedule
        lønseddel, lønspecifikation, payslip, pay slip, paycheck, salary slip ~ løn, salary
        løn, salary, wage, pay ~ lønseddel, lønspecifikation, payslip, timeløn
        tjener penge, indkomst, income, indtægt ~ løn, lønseddel, lønspecifikation, salary
        tjene, tjener, earn ~ løn, lønseddel, lønspecifikation
        pension, pensionsordning ~ pensionsopsparing
        cv, resume, curriculum vitae
        ansøgning, application, jobansøgning, cover letter, motiveret ansøgning ~ motivationsbrev, motivation letter, følgebrev
        anbefaling, recommendation, reference, letter of recommendation ~ udtalelse
        udtalelse, statement ~ anbefaling
        afslag, rejection ~ afvist
        jobsamtale, job interview ~ samtale, interview
        interview ~ samtale, transskription
        vejledning, guide, instruktion, instructions, how to ~ manual, håndbog, tutorial, trin for trin
        referat, mødereferat, minutes, meeting minutes, meeting notes ~ mødenoter, møde, meeting
        møde, meeting ~ referat, mødereferat, meeting notes, mødenoter
        mødenoter, meeting notes ~ referat, møde, noter
        vejleder, supervisor ~ vejledermøde, vejledning
        vejledermøde, supervisor meeting ~ vejleder, supervisor
        kørselsgodtgørelse, kørepenge, mileage allowance ~ kørsel, udlæg

        # Money and papers
        faktura, invoice, regning, bill ~ rykker, betalingspåmindelse
        regning, bill ~ elregning, opkrævning
        rykker, betalingspåmindelse, reminder, payment reminder ~ faktura
        kvittering, receipt, bon ~ ordrebekræftelse, købsbevis, order confirmation
        ordrebekræftelse, order confirmation ~ kvittering, ordre, order
        tilbud, quote, offer, proposal ~ pris, overslag
        overslag, estimate ~ tilbud
        prisliste, price list, priser, prices ~ pris, price, koster, timepris
        pris, price, koster, cost ~ prisliste, priser, tilbud
        kunde, client, customer ~ kundeliste
        medlem, member ~ medlemskab, membership
        kontakt, contact ~ kontaktliste, adresse
        regnskab, accounts, bogføring, accounting ~ årsregnskab, bilag
        moms, vat ~ momsindberetning, momsangivelse
        budget ~ økonomi, udgifter, forbrug
        kontoudtog, account statement ~ bank, konto, saldo
        bank ~ kontoudtog, konto
        årsopgørelse, selvangivelse, skatteopgørelse, tax return, annual tax statement ~ skat, tax, restskat
        forskudsopgørelse, forskud, preliminary tax ~ skat, tax, skattekort
        skat, tax ~ årsopgørelse, forskudsopgørelse, selvangivelse
        su, statens uddannelsesstøtte, student grant ~ su lån
        lån, loan ~ gæld, låneaftale
        opsparing, savings
        timeregistrering, time tracking, timesheet, timeseddel ~ timer
        databehandleraftale, data processing agreement, dpa ~ gdpr, persondata
        fuldmagt, power of attorney
        klage, complaint ~ reklamation
        garanti, warranty ~ reklamationsret, kvittering

        # Home
        lejekontrakt, lejeaftale, huslejekontrakt, lease, tenancy agreement ~ lejemål, udlejer
        lejemål, tenancy ~ lejekontrakt, lejeaftale, lejlighed
        lejlighed, apartment, flat, bolig ~ værelse, lejemål
        husleje, rent ~ leje, boligstøtte
        indflytningsrapport, indflytningssyn, move in report ~ indflytning
        fraflytning, fraflytningsopgørelse, moving out ~ depositum
        forsikring, insurance, police, forsikringspolice, insurance policy ~ indboforsikring, rejseforsikring, ulykkesforsikring, skadesanmeldelse
        internet, bredbånd, broadband ~ wifi
        wifi, wi fi, trådløst netværk, gæstenet ~ internet, netværk, network, router
        kode, adgangskode, kodeord, password, passcode ~ login, pinkode
        adgangskode, kodeord, password, kode ~ login
        login, log ind, sign in ~ adgangskode, password, adgang
        opskrift, recipe

        # Identity and health
        pas, passport ~ billedid
        kørekort, driving licence, driving license, driver's license, drivers license ~ kørebevis
        fødselsattest, dåbsattest, birth certificate
        vaccination, vaccine, vaccinationskort ~ vaccinationer
        lægeerklæring, medical certificate ~ læge, doctor
        blodprøve, blood test ~ blodprøvesvar
        tandlæge, tandklinik, dentist ~ tandlægeregning
        bøde, fine, bødeforlæg ~ parkeringsafgift

        # Studies
        karakterudskrift, eksamensudskrift, karakterblad, transcript, transcript of records ~ karakterer, karakter, grades
        karakter, karakterer, grade, grades ~ karakterudskrift, eksamensudskrift, transcript
        studiebekræftelse, indskrivningsbekræftelse, enrolment, enrollment, proof of enrolment, confirmation of enrolment ~ studieaktiv
        rapport, report ~ projektrapport, afhandling
        speciale, afhandling, thesis ~ bachelorprojekt
        noter, note, notes, notater, notat ~ mødenoter
        slides, præsentation, presentation, slideshow, slide deck ~ oplæg, fremlæggelse, .pptx, .ppt, .key, .odp
        fremlæggelse, oplæg ~ præsentation, slides, presentation, .pptx
        forelæsning, lecture ~ slides, undervisning
        eksamen, exam, eksaminer ~ prøve, eksamenssæt, written exam, forsvar
        prøve, test ~ eksamen, exam
        eksamensplan, exam schedule, exam plan, eksamensskema ~ eksamen, exam
        eksamensbevis, diplom, diploma ~ studenterbevis, bevis, certificate
        opgave, assignment, exercise, øvelse ~ aflevering, handin, hand in
        aflevering, handin, hand in, submission, assignment ~ opgave
        semester, term
        gruppekontrakt, gruppeaftale, group contract ~ samarbejdsaftale
        problemformulering, problem statement ~ problem
        kravspecifikation, requirements, requirements specification ~ krav
        spørgeskema, survey, questionnaire ~ svar
        udveksling, exchange, udvekslingsophold
        studieordning, curriculum ~ uddannelse
        tidsplan, schedule, time plan ~ plan, kalender
        certifikat, certificate, kursusbevis, certification ~ bevis, diplom, kursus
        kursus, course, kurser
        projekt, project

        # Travel and leisure
        billet, ticket ~ boardingkort, boardingpass, togbillet, flybillet
        boardingkort, boardingpass, boarding pass ~ billet, flybillet
        flybillet, plane ticket, flight ticket ~ boardingpass, boardingkort, billet, flight
        togbillet, train ticket ~ billet
        hotel ~ reservation, booking, overnatning
        booking, reservation, bestilling ~ bekræftelse
        rejse, trip, travel, tur ~ rejseplan, itinerary
        jul, christmas, xmas
        fødselsdag, birthday
        gave, gift, present ~ ønskeliste, gaveønsker
        julegave, christmas gift ~ gaveønsker, ønskeliste
        ønskeliste, wish list ~ gaveønsker
        ski, skitur, skiferie, ski trip
        invitation, indbydelse
        bestyrelse, board ~ bestyrelsesmøde
        cykel, bike, bicycle
        bil, car

        # Files
        hjemmeside, website, webside, web site ~ web
        webhotel, hosting ~ domæne
        domæne, domain ~ webhotel, hosting
        logo ~ ikon, icon
        plakat, poster ~ flyer
        skærmbillede, screenshot, skærmklip, skærmdump, udklip, snip ~ capture
        skærmoptagelse, screen recording ~ optagelse
        optagelse, recording ~ .m4a, .mp4, .wav
        program, programmer, app ~ installer, setup, .exe, .msi
        film, movie ~ .mp4, .mkv, .mov, .avi
        musik, music, sang, song ~ .mp3, .flac, .wav
        mail, email, e mail ~ .eml, .msg
        kalender, calendar ~ .ics
        skabelon, template
        kladde, udkast, draft
        endelig, final, færdig
        diagram, chart ~ .drawio
        gammel, old ~ arkiv
        underskrevet, signed ~ underskrift
        idé, ideer, idea, ideas ~ forslag, inspiration
        dansk, danish
        engelsk, english
        tysk, german
        svensk, swedish
        fransk, french
        spansk, spanish
        fejl, error, fejlmeddelelse, error message ~ bug
        backup, sikkerhedskopi
        """;

    private static readonly Dictionary<string, SearchTerm[]> ByWord = Build();

    /// <summary>Every word and phrase on the list, normalized.</summary>
    public static IReadOnlyCollection<string> All => ByWord.Keys;

    public static bool Knows(string word) => ByWord.ContainsKey(word);

    /// <summary>Other words for a normalized word or phrase, the closest first.</summary>
    public static IReadOnlyList<SearchTerm> For(string word) => ByWord.GetValueOrDefault(word, []);

    private static Dictionary<string, SearchTerm[]> Build()
    {
        var weights = new Dictionary<string, Dictionary<string, double>>(StringComparer.Ordinal);
        foreach (var line in List.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (line.StartsWith('#'))
            {
                continue;
            }

            var halves = line.Split('~');
            var same = Read(halves[0]);
            var related = halves.Length > 1 ? Read(halves[1]) : [];
            foreach (var word in same)
            {
                foreach (var other in same)
                {
                    Link(word, other, SameMeaning);
                }

                foreach (var other in related)
                {
                    Link(word, other, Related);
                    Link(other, word, Related);
                }
            }
        }

        return weights.ToDictionary(
            pair => pair.Key,
            pair => pair.Value.OrderByDescending(other => other.Value).Select(other => new SearchTerm(other.Key, other.Value)).ToArray(),
            StringComparer.Ordinal);

        void Link(string from, string to, double weight)
        {
            if (from == to || from.StartsWith('.'))
            {
                return;
            }

            if (!weights.TryGetValue(from, out var others))
            {
                weights[from] = others = new(StringComparer.Ordinal);
            }

            others[to] = Math.Max(weight, others.GetValueOrDefault(to));
        }
    }

    private static string[] Read(string words) =>
    [
        .. words.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(word => word.StartsWith('.') ? word : string.Join(' ', TextNormalizer.Words(word))),
    ];
}
