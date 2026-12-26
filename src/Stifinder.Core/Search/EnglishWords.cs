using Stifinder.Core.Model;
using Stifinder.Core.Text;

namespace Stifinder.Core.Search;

/// <summary>
/// Everyday English words and what they are called in Danish files, used for English questions only. Some mean something
/// else in Danish ("gift", "bag", "fire"), so they cannot be among <see cref="Synonyms"/>, which go both ways.
/// </summary>
internal static class EnglishWords
{
    /// <summary>
    /// One idea per line. The words before > are English and mean the same. After > come the Danish ones, and after ~ what
    /// is only related. Verbs lead to what they leave behind: who "signed up" has a "tilmelding".
    /// </summary>
    private const string List = """
        # What was done
        applied, apply, applying > ansøgning, application
        booked, book > booking, reservation, bestilling
        paid, pay, pays, paying > betaling, betalt, payment ~ kvittering, faktura, receipt, invoice
        bought, buy, buying, purchased, purchase > køb, købt, purchase ~ kvittering, receipt, ordre, order
        ordered > ordre, bestilling, order
        cost, costs > pris, price ~ faktura, tilbud, invoice, quote
        charged, charge > opkrævning, gebyr ~ faktura, invoice
        owe, owed, owes > gæld, skylder, debt ~ faktura, rykker, reminder
        earn, earned > løn, indkomst, salary, income
        signed up, sign up, enrolled, enroll, enrol > tilmelding, registration, enrolment
        registered, register > registrering, tilmelding, registration
        joined, join > indmeldelse, medlemskab, membership
        cancelled, canceled, cancel > opsigelse, afbestilling, aflysning, cancellation
        renewed, renew > fornyelse, renewal
        extended, extend > forlængelse, extension
        resigned, resign, quit > opsigelse, resignation
        fired, dismissed, laid off > opsigelse, afskedigelse, dismissal, redundancy
        hired, employed > ansættelse, ansættelseskontrakt, employment, employment contract
        promoted > forfremmelse, promotion
        complained, complain > klage, reklamation, complaint
        apologised, apologized, apologise, apologize > undskyldning, apology
        agreed, agree > aftale, agreement
        promised, promise > løfte, aftale
        decided, decide > beslutning, afgørelse, decision ~ referat, minutes
        approved, approve > godkendelse, godkendt, approval
        rejected, refused, denied, turned down > afslag, afvist, rejection
        accepted, accept > accept, godkendt, acceptance
        confirmed, confirm > bekræftelse, confirmation
        invited, invite > invitation, indbydelse
        delivered, deliver, delivery > levering, leveret, delivery ~ pakke, forsendelse
        returned, return > returnering, returseddel ~ retur, refusion
        refunded, refund > refusion, refundering, tilbagebetaling
        shipped, shipping > forsendelse, fragt, shipment ~ pakke, levering
        repaired, repair, fixed, fix, mended > reparation, repair ~ værksted, service
        installed, install > installation, opsætning, setup ~ vejledning, manual
        assembled, assemble > samlevejledning, montering, assembly
        inspected, inspect > inspektion, eftersyn, syn, inspection
        measured, measure, measurements > mål, opmåling, measurements
        weighed, weigh, weight > vægt, vejer, weight
        built, build > byggeri, bygge ~ tegning, byggetilladelse
        painted, paint, painting > maling, malet
        cleaned, clean, cleaning > rengøring, cleaning
        moved, moving > flytning, flytte
        rented, rent, renting > leje, udlejning, rental ~ lejekontrakt, husleje
        parked, parking > parkering
        travelled, traveled, travel, travelling > rejse, trip
        flew, fly, flying, flight, flights, plane > fly, flyrejse, flybillet, flight ~ boardingkort, boarding pass, rejseplan, itinerary
        drove, drive, driving > kørsel, køre
        married, marry, marriage > bryllup, vielse, ægteskab, wedding, marriage
        divorced, divorce > skilsmisse, separation
        died, dead, death > død, dødsfald ~ begravelse, dødsattest
        born, birth > født, fødsel, birth
        graduated, graduate, graduation > dimission, eksamensbevis, diploma ~ studentereksamen
        taught, teach > undervisning, lesson
        trained, train up > oplæring, training
        practise, practised > øvelse, træning, practice
        performed, perform > optræden, forestilling, performance
        recorded, record > optagelse, recording
        translated, translate > oversættelse, translation
        vaccinated, shots, shot, jab > vaccination, vaccine
        prescribed, prescribe > recept, medicin, prescription
        diagnosed, diagnosis > diagnose, diagnosis ~ journal
        examined, exam, exams > eksamen, prøve ~ undersøgelse
        passed, failed, resit > bestået, eksamen ~ karakter, grade
        donated, donate, donation > donation, gave, bidrag
        borrowed, borrow, lent, lend > lån, udlån, loan
        inherited, inherit, inheritance > arv, inheritance ~ testamente, skifteret
        stolen, stole, theft, burglary, robbed > tyveri, stjålet, indbrud ~ anmeldelse, politi
        crashed, crash, collision > uheld, sammenstød ~ skadesanmeldelse
        hurt, injured, injury > skade, tilskadekomst ~ arbejdsskade
        broke, broken > gået i stykker, ødelagt, defekt ~ reparation, skade
        leaked, leaking, leaks, burst, bursts > lækage, utæt, vandskade, leak
        allowed, permitted > tilladt, tilladelse ~ regler, rules, husorden, reglement
        forbidden, banned > forbudt ~ regler, rules, husorden
        scanned > scan, scanning
        printed > print, udskrift
        planned, plan to > plan, planlægning
        changed, change > ændring, ændringer
        lost, missing > mistet, tabt, bortkommet
        found > fundet
        won, winner > vinder, vundet
        cooked, cook, cooking > madlavning, opskrift, recipe
        baked, bake, baking > bagning, opskrift, recipe
        knitted, knit > strik, strikkeopskrift, knitting
        sewn, sew, sewing > syning, symønster
        planted, plant, plants > planter, plante
        watered, watering > vanding, vande
        insured, insure > forsikring, forsikret, insurance

        # People
        boss, manager, supervisor > chef, leder ~ direktør
        colleague, colleagues, coworker, coworkers > kollega, kolleger
        employer > arbejdsgiver
        customer, client > kunde, kunder
        owner > ejer
        tenant, renter > lejer
        landlord, landlady > udlejer
        lodger, roommate, flatmate, housemate > bofælle, roommate ~ fremleje, lejer
        friend, friends > ven, venner, veninde
        guest, guests > gæst, gæster
        child, kid, kids, children > barn, børn
        baby, babies, newborn, infant > baby, spædbarn
        twins > tvillinger
        wife, spouse > kone, hustru, ægtefælle
        husband > mand, ægtemand, ægtefælle
        fiance, fiancee > forlovede
        sibling, siblings > søskende
        grandparents > bedsteforældre
        grandson, granddaughter, grandchild, grandchildren > barnebarn, børnebørn
        nephew > nevø
        godmother, godfather > gudmor, gudfar
        nurse > sygeplejerske
        surgeon > kirurg ~ operation
        electrician > elektriker
        plumber, plumbing > vvs, blikkenslager
        carpenter, joiner > tømrer, snedker
        painter, decorator > maler
        builder, contractor > håndværker, entreprenør, bygherre
        gardener > gartner
        cleaner > rengøring, rengøringshjælp
        architect > arkitekt
        accountant, bookkeeper > revisor, bogholder
        mechanic > mekaniker, autoværksted
        hairdresser, haircut > frisør
        author, writer > forfatter
        teacher, tutor > lærer, underviser
        student, pupil > elev, studerende
        volunteer, volunteers > frivillig, frivillige
        priest, vicar, pastor > præst
        police > politi
        caretaker, janitor > vicevært, varmemester
        team, squad > hold, team

        # House and garden
        address > adresse
        property > ejendom, bolig
        room, rooms > værelse, rum
        bed > seng
        table > bord
        chair, chairs > stol
        desk > skrivebord
        shelf, shelves, shelving > hylde, hylder, reol
        cabinet, cupboard > skab
        drawer > skuffe
        carpet, rug > tæppe
        blinds > persienner, rullegardin ~ gardin
        lamp, light, lights, lighting > lampe, belysning
        bulb, lightbulb > pære
        mirror > spejl
        sink > vask, håndvask
        tap, faucet > vandhane, blandingsbatteri
        shower > bruser, brusebad
        toilet, loo > toilet, wc
        drain, drains > afløb, kloak
        pipe, pipes > rør
        hose > slange
        pump > pumpe
        radiator, heater > radiator, varmeapparat
        heating > varme, fjernvarme, opvarmning
        thermostat > termostat
        fireplace, stove, woodburner > brændeovn, pejs
        ceiling > loft
        stairs, staircase, stairwell > trappe, opgang
        hallway, hall, landing > gang, entre, opgang
        wall, walls > væg, mur
        window, windows > vindue, vinduer
        door, doors > dør, døre
        lock, locks > lås
        gate > port, låge
        driveway > indkørsel
        shed > skur, redskabsskur
        yard, garden > have, gård, haveforening
        lawn, grass > græsplæne, græs
        patio, terrace, deck, decking > terrasse
        allotment > kolonihave, nyttehave, haveforening
        seeds, seed > frø
        flower, flowers > blomst, blomster
        pot, pots, flower pot > krukke, potte, urtepotte, blomsterkrukke
        tree, trees > træ, træer
        bush, shrub > busk
        gravel > grus
        wood, timber, lumber > træ, brænde, tømmer
        firewood > brænde
        drill, drilling > bore, boring, boremaskine
        ladder > stige
        screw, screws > skrue, skruer
        noise, noisy, loud > støj, larm ~ husorden, naboklage
        bin, bins, trash, garbage, waste > skraldespand, affald, renovation ~ tømning, sortering
        recycling > genbrug, affaldssortering ~ affald
        laundry > vask, vasketøj, vaskeri ~ vasketider
        flood, flooding > oversvømmelse, vandskade
        fire > brand ~ brandvæsen, evakuering
        damage, damaged > skade, skader, beskadiget
        electricity, power > strøm, el, elregning
        utilities > forbrug, forsyning ~ elregning, vandregning
        maintenance > vedligeholdelse, vedligehold
        renovation, refurbishment > renovering, ombygning
        extension > tilbygning, forlængelse
        housing > bolig, boligforening ~ lejebolig
        cottage, cabin > sommerhus, hytte
        tent > telt

        # Machines
        telly, television > tv, fjernsyn
        phone, mobile, cell, cellphone, smartphone > telefon, mobil, mobiltelefon
        charger > oplader
        battery, batteries > batteri, batterier
        cable, cord, lead > kabel, ledning
        plug, socket > stik, stikkontakt
        remote > fjernbetjening
        screen, monitor > skærm
        keyboard > tastatur
        speaker, speakers > højttaler
        headset > headset, høretelefoner
        printer, ink, toner > printer, blækpatron
        router, network > router, netværk
        machine > maskine
        kettle > elkedel
        toaster > brødrister
        mixer, blender > røremaskine, blender
        coffee > kaffe
        instructions > vejledning, brugsanvisning, manual, brugervejledning, user guide
        spare parts, parts > reservedele
        serial > serienummer
        smoke > røg ~ røgalarm
        beep, beeping, beeps > bipper, bip ~ alarm

        # Car and travel
        van > varevogn, kassevogn
        wheel, wheels > hjul
        brake, brakes > bremse, bremser
        engine > motor
        dent, scratch > bule, ridse ~ skade
        speeding > fartbøde ~ bøde
        fine, fines > bøde, bøder
        towing, trailer > trailer, anhænger
        train, trains > togbillet, togrejse, tog
        bus, coach > bus
        ship, cruise > skib, krydstogt
        trip, journey, getaway > rejse, trip, tur ~ rejseplan, ferie
        vacation, holiday, holidays > ferie, vacation, holiday ~ rejse, rejseplan
        luggage, suitcase, baggage > bagage, kuffert
        packing > pakkeliste
        map > kort
        route, directions > rute, rutevejledning
        beach > strand
        mountain, mountains, hiking, hike > vandretur, bjerg
        skiing, ski > ski, skiferie
        tour, excursion > tur, rundvisning
        embassy > ambassade
        abroad > udland, udlandet

        # Health
        eye, eyes > øje, øjne
        ear, ears > øre
        nose > næse
        throat > hals
        heart > hjerte ~ hjertescanning, ekg, kardiologi, cardiology
        stomach, belly > mave
        back > ryg
        neck > nakke
        foot, feet, ankle > fod, ankel
        hand, wrist, arm > hånd, håndled, arm
        leg, legs > ben
        hip > hofte
        lungs > lunger
        skin, rash > hud, udslæt
        crown > krone
        filling > plombe
        pills, pill, tablets, meds, medication > tabletter, piller, medicin, medicine
        cough, cold > hoste, forkølelse
        flu > influenza
        infection > infektion, betændelse
        bandage, plaster, plaster cast > forbinding, plaster, gips
        symptoms > symptomer
        treatment > behandling
        ward, clinic > afdeling, klinik
        ambulance, emergency > ambulance, akut, nødsituation
        disability, disabled > handicap, funktionsnedsættelse
        glasses, spectacles, lenses > briller, kontaktlinser
        wheelchair > kørestol
        diabetes, insulin > diabetes, sukkersyge, insulin
        allergic > allergi, allergy
        vegetarian, vegetarians, vegan, vegans > vegetar, veganer, vegetarisk
        height > højde
        exercises, exercise, workout > øvelser, træning, træningsprogram
        gym > fitness, træningscenter, motion
        mental > psykisk, psykolog

        # Animals
        dog, puppy, puppies > hund, hvalp
        cat, kitten, kittens > kat, killing
        vet, veterinary > dyrlæge
        fish > fisk
        bird, parrot > fugl, papegøje
        rabbit, rabbits > kanin
        pony, pig, cow, sheep > pony, gris, ko, får
        bee, bees, hive > bi, bistade

        # Food and party
        food > mad, madvarer
        meal, meals > måltid, mad, madplan
        groceries, shopping > indkøb, indkøbsliste ~ dagligvarer
        dinner, supper > aftensmad, middag
        lunch > frokost
        bread, loaf > brød
        potato, potatoes > kartoffel, kartofler
        meat > kød
        vegetables, veg > grøntsager
        jam, marmalade > marmelade, syltetøj
        wine > vin
        beer > øl
        candle, candles > lys, stearinlys
        candy, sweets > slik
        gift, gifts, present, presents > gave, gaver, gaveliste ~ ønskeliste
        wishlist > ønskeliste
        speech, speeches, toast > tale
        song, songs, lyrics, hymn, hymns > sang, sange, sangtekst, salme, salmer
        anniversary > jubilæum, årsdag, bryllupsdag
        costume > kostume, udklædning
        venue > lokale, festlokale
        raffle, lottery > lotteri, tombola
        cemetery, grave, graveyard > gravsted, kirkegård ~ begravelse
        church > kirke
        service > gudstjeneste, service

        # School and free time
        class, classes > hold, klasse, undervisning
        homework > lektier
        grade, grades, marks > karakter, karakterer
        paper, essay > opgave, essay
        reading > læsning, pensum
        curriculum, syllabus > pensum, studieplan
        term, semester > semester
        field, trip > udflugt, tur
        attendance > fremmøde, fravær
        absence, absent > fravær
        permission > tilladelse, samtykke
        babysitting > babysitter, børnepasning
        toy, toys > legetøj
        game, games > spil
        chess > skak
        soccer, football > fodbold
        match > kamp
        season > sæson
        coach > træner
        workshop > workshop, værksted
        play, theatre, theater > teater, teaterstykke
        script, screenplay > manuskript
        novel > roman
        chapter > kapitel
        poem > digt
        sheet music, score > noder
        movie, movies, film > film
        exhibition > udstilling
        clothes, clothing > tøj
        shoes, boots > sko, støvler
        jacket, coat > jakke, frakke
        dress > kjole
        suit > jakkesæt, habit
        sweater, jumper, cardigan > sweater, trøje
        trousers, pants > bukser
        size, sizes > størrelse, str
        wool, yarn > uld, garn
        fabric > stof
        bag, purse, handbag, backpack > taske, rygsæk
        umbrella > paraply
        ring, necklace, bracelet > ring, halskæde, armbånd
        clay, pottery, ceramics, kiln, glaze > ler, keramik, glasur, ovn

        # Work and papers
        meeting, meetings > møde ~ referat, dagsorden
        minutes > referat, mødereferat
        summary > resume, opsummering
        delay, delayed > forsinkelse, forsinket
        roster, rota, shifts > vagtplan, vagter
        break, breaks > pause
        overtime > overarbejde, overtid
        annual leave, paid leave, days off, vacation days, holiday allowance, leave balance > ferie, feriedage, feriesaldo, ferieoversigt
        raise > lønforhøjelse, lønstigning
        tips > drikkepenge
        workplace, office > arbejdsplads, kontor
        safety > sikkerhed
        uniform > uniform, arbejdstøj
        training > oplæring, kursus, træning
        apprenticeship, internship > praktik, læreplads, lærling
        review, reviews > anmeldelse, evaluering
        feedback, comments > feedback, kommentarer
        form, forms > formular, blanket, skema
        letter > brev
        stamp, postage > frimærke, porto
        envelope > kuvert
        parcel, package > pakke
        signature > underskrift
        identity, id > legitimation, id
        photo id > legitimation
        copy > kopi
        list > liste
        draft, drafts > kladde, udkast
        rules, rule > regler, reglement, vedtægter
        law > lov
        court, lawsuit > ret, retssag
        appeal > klage, anke
        witness > vidne
        claim, claims > skadesanmeldelse, krav
        benefits, welfare > ydelser, dagpenge, kontanthjælp
        citizenship > statsborgerskab
        residence, residency > ophold, opholdstilladelse, opholdskort
        language > sprog
        tax, taxes > skat, årsopgørelse
        deposit > depositum, indskud
        discount, voucher, coupon > rabat, rabatkode, gavekort
        price, prices > pris, prisliste
        estimate, quote, quotation > overslag, tilbud
        debt > gæld
        savings > opsparing
        interest > rente
        loan > lån
        balance > saldo
        statement > opgørelse, kontoudtog
        account > konto, regnskab
        accounts, bookkeeping > regnskab, bogføring
        credit card, debit card > kreditkort, betalingskort
        money, cash > penge, kontanter
        market, fair, stall > marked, bod
        sale, sales > salg
        stock, inventory > lager, lagerliste
        opening > åbning
        event, events > arrangement, begivenhed
        schedule, timetable > skema, tidsplan, program
        expiration, expiry, expires, expire > udløb, udløbsdato
        weather, forecast > vejr, vejrudsigt
        wind, storm > storm, vind
        solar > solceller
        """;

    /// <summary>Those that are also Danish. In a question that may be Danish, they are left as they are.</summary>
    private static readonly HashSet<string> AlsoDanish = new(StringComparer.Ordinal)
    {
        "bag", "fire", "gift", "form", "list", "book", "fly", "hose", "lead", "light", "fine", "fines", "back", "arm", "hip", "pot", "van", "bus", "ring", "service", "match", "play", "paper", "score", "coach", "sale", "film",
        "id", "pension", "plan", "gas", "fair", "plug", "ski", "guitar", "baby", "hamster", "pony", "team", "tour", "route", "script", "roman", "tips", "accept", "invitation", "donation", "installation", "stole", "found",
        "record", "repair", "return", "cancel", "change", "form", "forms", "semester", "workshop", "term", "toast", "uniform", "crash", "cost", "marks", "mental", "museum", "garage", "terrace", "radiator", "headset", "blender",
        "mixer", "router", "printer", "printed", "scanned", "toilet", "trailer", "monitor", "feedback", "review", "summary", "store", "stock", "market", "copy", "class", "size", "build", "born", "lent", "dent", "hall", "gate",
    };

    private static readonly Dictionary<string, SearchTerm[]> ByWord = Build();

    /// <summary>Every English word and phrase on the list, normalized.</summary>
    public static IReadOnlyCollection<string> All => ByWord.Keys;

    /// <summary>True for a word or phrase on the list that nobody would write in Danish.</summary>
    public static bool IsOnlyEnglish(string word) => Find(word) is { } key && !AlsoDanish.Contains(key) && !DanishWords.IsKnown(word) && !FillerWords.Contains(word);

    /// <summary>Other words for an English word or phrase, the closest first. "Gifts" has those of "gift".</summary>
    public static IReadOnlyList<SearchTerm> For(string word) => Find(word) is { } key ? ByWord[key] : [];

    private static string? Find(string word) =>
        ByWord.ContainsKey(word) ? word : EnglishQuestion.Singulars(word).FirstOrDefault(ByWord.ContainsKey);

    private static Dictionary<string, SearchTerm[]> Build()
    {
        var weights = new Dictionary<string, Dictionary<string, double>>(StringComparer.Ordinal);
        foreach (var line in List.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (line.StartsWith('#'))
            {
                continue;
            }

            var related = line.Split('~');
            var sides = related[0].Split('>');
            var words = Synonyms.Read(sides[0]);
            foreach (var word in words)
            {
                if (!weights.TryGetValue(word, out var others))
                {
                    weights[word] = others = new(StringComparer.Ordinal);
                }

                Add(others, word, [.. words, .. Synonyms.Read(sides[1])], Synonyms.SameMeaning);
                Add(others, word, related.Length > 1 ? Synonyms.Read(related[1]) : [], Synonyms.Related);
            }
        }

        return weights.ToDictionary(
            pair => pair.Key,
            pair => pair.Value.OrderByDescending(other => other.Value).Select(other => new SearchTerm(other.Key, other.Value)).ToArray(),
            StringComparer.Ordinal);

        static void Add(Dictionary<string, double> others, string word, string[] more, double weight)
        {
            foreach (var other in more.Where(other => other != word))
            {
                others[other] = Math.Max(weight, others.GetValueOrDefault(other));
            }
        }
    }
}
