using Stifinder.Core.Model;
using Stifinder.Core.Text;

namespace Stifinder.Core.Search;

/// <summary>
/// Other words for the same thing, Danish and English. Edit <see cref="List"/> to teach the search a word.
/// </summary>
internal static class Synonyms
{
    public const double SameMeaning = 0.9;
    public const double Related = 0.5;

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
        arbejde, job, work ~ ansættelse, stilling, vagt, vagtplan, shift
        stilling, position, job ~ ansættelse
        opsigelse, resignation, termination ~ opsagt, fratrædelse, fyring, afskedigelse
        fyring, afskedigelse, dismissal, bortvisning ~ opsigelse, fratrædelse
        opsigelsesvarsel, notice period, period of notice ~ opsigelse, varsel
        tavshedspligt, fortrolighed, confidentiality, nda, non disclosure ~ fortrolighedserklæring, tavshedserklæring, fortrolighedsaftale
        fortrolighedserklæring, tavshedserklæring, fortrolighedsaftale, nda, non disclosure agreement, confidentiality agreement ~ fortrolighed, tavshedspligt
        hjemmearbejde, hjemmearbejdsdag, working from home, home office, remote work ~ hjemmefra
        sygdom, sick leave, sygefravær ~ syg, sygemelding, sygedagpenge
        sygemelding, sick note ~ sygdom, mulighedserklæring, lægeerklæring
        barsel, barselsorlov, parental leave, maternity leave, forældreorlov ~ orlov, barselsdagpenge
        orlov, leave of absence ~ barsel
        dagpenge, unemployment benefits, a kasse, akasse, arbejdsløshedskasse ~ ledighed, ledig, dagpengekort, jobcenter
        kontanthjælp, uddannelseshjælp ~ ydelse, jobcenter
        fagforening, trade union, union ~ medlemskab, kontingent
        overarbejde, overtid, overtime, afspadsering ~ timer, tillæg
        lønforhandling, lønstigning, lønsamtale, pay rise, salary negotiation ~ løn, lønseddel
        medarbejderudviklingssamtale, mus samtale, udviklingssamtale, performance review, appraisal ~ samtale
        straffeattest, criminal record, børneattest ~ attest
        oplæring, onboarding, introforløb ~ introduktion, tjekliste
        praktik, internship, praktikplads, praktikophold ~ praktikaftale, praktikrapport
        studiejob, studentermedhjælper, student job, student assistant ~ job, arbejde, deltidsjob
        stillingsbeskrivelse, funktionsbeskrivelse, jobbeskrivelse, job description ~ stilling
        prøvetid, probation, probation period ~ ansættelseskontrakt
        udlæg, expense, expense claim, expenses claim, mileage claim, rejseafregning, udlægsafregning ~ kvittering, refusion
        organisationsdiagram, org chart ~ organisation, diagram
        ferie, holiday, vacation ~ rejse, holidays
        vagtplan, vagtskema, rota, shift plan, shift schedule, work schedule, arbejdsplan, arbejdstider ~ vagt, shift, schedule, arbejde
        vagt, shift, på arbejde, at work ~ vagtplan, schedule, arbejde
        lønseddel, lønspecifikation, lønudskrift, løncheck, payslip, pay slip, pay stub, paycheck, salary slip, got paid, get paid ~ løn, salary
        løn, salary, wage, pay ~ lønseddel, lønspecifikation, payslip, timeløn
        tjener penge, indkomst, income, indtægt ~ løn, lønseddel, lønspecifikation, salary
        tjene, tjener, earn ~ løn, lønseddel, lønspecifikation
        pension, pensionsordning, pension scheme, retirement ~ pensionsopsparing, ratepension, livrente, aldersopsparing, atp
        cv, resume, curriculum vitae
        ansøgning, application, jobansøgning, cover letter, motiveret ansøgning ~ motivationsbrev, motivation letter, følgebrev
        anbefaling, recommendation, reference, letter of recommendation, reference letter ~ udtalelse
        udtalelse, statement ~ anbefaling
        afslag, rejection, rejection letter ~ afvist, afvisning
        jobtilbud, job offer ~ ansættelse, kontrakt, tilbud
        jobopslag, stillingsopslag, jobannonce, job posting, job ad ~ stilling, job
        jobsamtale, ansættelsessamtale, job interview ~ samtale, interview
        interview ~ samtale, transskription
        transskription, transskribering, interviewudskrift, udskrift af interview, udskrift af interviewet, interview transcript ~ interview, udskrift
        vejledning, guide, instruktion, instructions, how to ~ manual, håndbog, tutorial, trin for trin
        referat, mødereferat, minutes, meeting minutes, meeting notes ~ mødenoter, møde, meeting
        personalemøde, staff meeting, team meeting ~ møde
        overtid, overarbejde, overtime ~ løn, timer
        opsigelsesvarsel, months notice, notice ~ opsigelse, varsel
        pædagogmedhjælper, nursery assistant ~ børnehave
        forlag, publisher ~ bog
        møde, meeting ~ referat, mødereferat, meeting notes, mødenoter
        mødenoter, meeting notes ~ referat, møde, noter
        vejleder, supervisor ~ vejledermøde, vejledning
        vejledermøde, supervisor meeting ~ vejleder, supervisor
        kørselsgodtgørelse, kørepenge, kilometerpenge, kilometergodtgørelse, kørselsregnskab, kørebog, mileage allowance, mileage log ~ kørsel, udlæg
        arbejdsgiver, arbejdsplads, employer, workplace ~ arbejde, virksomhed
        chef, leder, boss, manager
        kollega, kolleger, colleague, colleagues, coworker ~ medarbejder
        feriepenge, feriekonto, holiday pay ~ ferie, løn
        feriedage, fridage, days off, time off ~ ferie
        velkomst, welcome ~ velkomstbrev, onboarding
        velkomstbrev, welcome letter ~ velkomst, onboarding
        arbejdsskade, work injury ~ skade, ulykke
        kompetence, kompetencer, skill, skills, færdigheder ~ cv
        visitkort, business card
        portfolio, portefølje
        dagsseddel, timeskema ~ timeregistrering

        # Money and papers
        faktura, invoice, regning, bill ~ rykker, betalingspåmindelse
        regning, bill ~ elregning, opkrævning
        opkrævning, indbetalingskort, girokort, payment slip ~ regning, betalingsservice
        betalingsservice, direct debit ~ opkrævning, betaling
        betaling, payment ~ kvittering, opkrævning, regning, betalingsservice
        rykker, betalingspåmindelse, rykkerbrev, rykkerskrivelse, reminder, payment reminder ~ faktura, inkasso, ubetalt
        ubetalt, unpaid, overdue, ikke betalt, not paid ~ rykker, betalingspåmindelse
        inkasso, debt collection ~ rykker, gæld
        gæld, debt, skylde, skylder, owe, owes ~ lån, låneaftale, inkasso, udlæg
        gældsbevis, låneaftale, lånekontrakt, loan agreement, promissory note ~ lån, loan, gæld
        kvittering, receipt, bon, kassebon, købskvittering ~ ordrebekræftelse, købsbevis, order confirmation
        købekontrakt, købsaftale, slutseddel, purchase agreement, bill of sale ~ købsbevis, salg
        returnering, retur, refund, refusion, tilbagebetaling ~ reklamation, kvittering
        gavekort, gift card, voucher, tilgodebevis
        ordrebekræftelse, order confirmation ~ kvittering, ordre, order
        tilbud, quote, offer, proposal ~ pris, overslag
        overslag, estimate, prisoverslag ~ tilbud
        udgift, udgifter, expenses, omkostninger, costs ~ budget, regnskab, forbrug
        prisliste, price list, takster ~ pris, price, timepris
        timepris, timeløn, hourly rate, hourly wage ~ prisliste, løn
        pris, priser, price, prices, koster, cost ~ prisliste, tilbud
        kunde, client, customer ~ kundeliste, kundekartotek
        leverandør, supplier, vendor
        medlem, member ~ medlemskab, membership
        fagforening, union, trade union ~ kontingent
        fagforeningskontingent, fagforening kontingent, union fee, union dues ~ fagforening, kontingent
        a kasse, unemployment fund ~ dagpenge
        dagpenge, unemployment benefit ~ a kasse
        1 kvartal, q1, first quarter
        2 kvartal, q2, second quarter
        3 kvartal, q3, third quarter
        4 kvartal, q4, fourth quarter
        medlemskab, membership, medlemskort, membership card ~ medlem, kontingent, abonnement
        kontingent, membership fee ~ medlemskab, opkrævning
        abonnement, subscription ~ medlemskab, fornyelse
        kontakt, contact ~ kontaktliste, adresse
        regnskab, accounts, bogføring, accounting ~ årsregnskab, bilag
        moms, vat ~ momsindberetning, momsangivelse, momsregnskab
        budget ~ økonomi, udgifter, forbrug, husholdning
        økonomi, finances ~ budget, regnskab, opsparing
        kontoudtog, account statement, bank statement, kontoudskrift, bankudskrift, kontooversigt, posteringsoversigt ~ bank, konto, saldo, posteringer
        bank ~ kontoudtog, konto, netbank
        konto, bankkonto, bank account ~ kontoudtog, kontonummer, iban, nemkonto
        kreditkort, betalingskort, dankort, credit card, debit card, bank card ~ hævekort
        overførsel, bank transfer, transfer ~ betaling, bank
        årsopgørelse, selvangivelse, skatteopgørelse, tax return, tax statement, annual tax statement, oplysningsskema ~ skat, tax, restskat
        forskudsopgørelse, forskud, preliminary tax ~ skat, tax, skattekort, trækprocent
        skattekort, tax card ~ skat, tax, forskudsopgørelse, trækprocent
        fradrag, tax deduction, deduction ~ skat, årsopgørelse, kørselsfradrag, befordringsfradrag, håndværkerfradrag
        kørselsfradrag, befordringsfradrag ~ fradrag, kørsel
        skat, tax, taxes ~ årsopgørelse, forskudsopgørelse, selvangivelse
        su, statens uddannelsesstøtte, student grant ~ su lån, legat
        su lån, student loan ~ su, lån
        legat, stipendium, scholarship ~ su, fondsansøgning
        lån, loan ~ gæld, låneaftale, gældsbevis
        boliglån, realkreditlån, realkredit, mortgage ~ lån
        opsparing, savings, børneopsparing, savings account
        aktier, aktie, stocks, shares, investering, investment, værdipapirer ~ depot, etf, udbytte
        timeregistrering, time tracking, timesheet, timeseddel, arbejdstimer ~ timer, hours
        databehandleraftale, data processing agreement, dpa ~ gdpr, persondata
        fuldmagt, power of attorney ~ fremtidsfuldmagt
        samtykke, samtykkeerklæring, consent, consent form ~ tilladelse
        tilladelse, permission, permit ~ bevilling, samtykke
        vilkår, betingelser, handelsbetingelser, terms, terms and conditions, terms of service ~ regler, aftale
        persondata, personoplysninger, personal data, gdpr, databeskyttelse, data protection, privatlivspolitik, privacy policy ~ databehandleraftale
        klage, complaint ~ reklamation, klagebrev, indsigelse
        reklamation, warranty claim ~ klage, garanti, reklamationsret
        garanti, garantibevis, warranty ~ reklamationsret, kvittering
        virksomhed, firma, company, business ~ cvr, enkeltmandsvirksomhed
        virksomhedsbevis, registreringsbevis, cvr nummer, cvr bevis, business registration ~ cvr, virksomhed
        enkeltmandsvirksomhed, sole proprietorship ~ virksomhed, cvr, freelance
        restskat, skattesmæk, back tax ~ årsopgørelse, skat
        overskydende skat, tax refund ~ årsopgørelse, skat
        rente, renter, interest rate ~ lån, bank
        afdrag, afbetaling, installment ~ lån, gæld, købekontrakt
        kreditnota, credit note ~ faktura
        ordre, order ~ ordrebekræftelse, bestilling
        pakke, parcel, forsendelse, shipment ~ levering, fragt
        levering, delivery, fragt, shipping ~ pakke, følgeseddel
        følgeseddel, delivery note, packing slip ~ levering, pakke
        honorar, fee ~ faktura
        tilskud, støtte, funding, subsidy ~ legat, fond
        frikort ~ skattekort

        # Home
        lejekontrakt, lejeaftale, huslejekontrakt, boligkontrakt, lejlighedskontrakt, lease, tenancy agreement, rental agreement, rental contract, lease agreement ~ lejemål, udlejer
        fremleje, fremlejekontrakt, sublet, sublease ~ lejekontrakt, udlejning
        udlejer, landlord ~ lejekontrakt, lejeaftale
        lejemål, tenancy ~ lejekontrakt, lejeaftale, lejlighed
        lejlighed, apartment, flat, bolig ~ værelse, lejemål, lejekontrakt
        værelse, room, kollegieværelse ~ kollegium, lejlighed, bolig
        kollegium, dorm, dormitory, student housing ~ værelse, kollegieværelse
        hus, house, parcelhus ~ bolig, ejendom
        ejendom, property, ejerbolig ~ hus, skøde, tilstandsrapport, energimærke
        husleje, rent, huslejeopkrævning ~ leje, boligstøtte, opkrævning
        boligstøtte, boligsikring, housing benefit ~ husleje, udbetaling danmark
        depositum, deposit ~ fraflytning, fraflytningsopgørelse
        indflytningsrapport, indflytningssyn, move in report ~ indflytning
        indflytning, moving in ~ indflytningsrapport, flytning
        fraflytning, fraflytningsopgørelse, fraflytningsrapport, fraflytningssyn, moving out, move out report ~ depositum, istandsættelse
        flytning, adresseændring, change of address ~ flyttefirma, indflytning, fraflytning
        husorden, ordensregler, husregler, husets regler, house rules ~ regler, beboer
        ejerforening, andelsforening, andelsbolig, boligforening, grundejerforening, housing association ~ generalforsamling, vedtægter, bestyrelse
        generalforsamling, general meeting, annual meeting ~ referat, dagsorden, vedtægter
        vedtægter, bylaws, statutes ~ forening
        dagsorden, agenda, mødeindkaldelse ~ møde, referat
        skøde, title deed ~ tinglysning, ejendom
        tilstandsrapport, energimærke, energimærkning, home inspection ~ hus, bolig
        tegning, plantegning, floor plan, blueprint, drawing, skitse, sketch
        strøm, el, elregning, elforbrug, electricity, electricity bill, power bill ~ energi, forbrug, elselskab, elmåler, kwh
        varme, varmeregning, fjernvarme, heating, heating bill ~ varmeregnskab, energi
        vandregning, vandforbrug, water bill ~ vand
        gasregning, gas bill ~ varme
        forbrugsregning, utility bill ~ elregning, vandregning, varmeregning, gasregning
        fast overførsel, standing order ~ betaling, bank
        indboliste, inventarliste, inventory ~ indbo
        flyttefirma, flyttemænd, moving company, removal company, removals, movers ~ flytning
        opbevaring, depotrum, storage unit
        ejendomsmægler, mægler, estate agent, real estate agent ~ bolig, salg
        byggetilladelse, building permit, planning permission ~ kommune, tilladelse
        tilbygning, house extension, home extension ~ ombygning
        loftsrum, attic
        tagrenovering, tagdækker, roof, roofer
        tagrende, tagrender, gutter, gutters
        skorsten, skorstensfejer, chimney, chimney sweep
        bygning, building ~ ejendom, opgang
        fliser, tiles, tiling
        maling, wall paint
        gardin, gardiner, curtain, curtains
        reol, bogreol, bookcase, bookshelf ~ samlevejledning
        klædeskab, garderobeskab, wardrobe ~ samlevejledning
        madras, mattress
        plæneklipper, græsslåmaskine, lawnmower, lawn mower
        drivhus, greenhouse
        symaskine, sewing machine
        symønster, snitmønster, sewing pattern
        hækling, hækleopskrift, crochet, crochet pattern
        mikrobølgeovn, microwave
        elkedel, kettle
        tyverialarm, burglar alarm ~ alarm
        røgalarm, smoke alarm, smoke detector ~ alarm
        forbrug, consumption ~ målerstand, aflæsning, elregning, varmeregning, vandregning
        målerstand, aflæsning, meter reading ~ forbrug, måler
        reparation, repair ~ håndværker, service
        håndværker, tømrer, elektriker, vvs, murer, craftsman, plumber, electrician, carpenter ~ tilbud, reparation, renovering
        renovering, ombygning, istandsættelse, renovation ~ håndværker
        rengøring, cleaning, rengøringsplan
        møbel, møbler, furniture ~ samlevejledning
        samlevejledning, monteringsvejledning, assembly instructions, brugsanvisning, brugervejledning, user manual, user guide ~ vejledning, instruktion, manual
        indbo, contents ~ indboforsikring
        forsikring, insurance, police, forsikringspolice, insurance policy ~ indboforsikring, rejseforsikring, ulykkesforsikring, skadesanmeldelse
        indboforsikring, contents insurance, home insurance, home insurance policy, husforsikring, familieforsikring ~ forsikring, police
        rejseforsikring, travel insurance, travel insurance policy ~ forsikring
        bilforsikring, ansvarsforsikring, kaskoforsikring, car insurance, car insurance policy, liability insurance ~ forsikring, police
        ulykkesforsikring, accident insurance ~ forsikring
        skade, skadesanmeldelse, insurance claim, damage report ~ forsikring, anmeldelse
        ulykke, accident, uheld ~ skade, skadesanmeldelse
        politianmeldelse, police report ~ anmeldelse, tyveri, politi
        tyveri, theft, stjålet, stolen, indbrud, burglary ~ anmeldelse, politianmeldelse
        internet, internetaftale, internetabonnement, bredbånd, broadband, fibernet ~ wifi, router
        mobilabonnement, telefonabonnement, phone plan ~ mobil, telefon, abonnement
        wifi, wi fi, trådløst netværk, gæstenet ~ internet, netværk, network, router
        kode, adgangskode, kodeord, password, passcode ~ login, pinkode
        adgangskode, kodeord, password, kode ~ login
        login, log ind, sign in ~ adgangskode, password, adgang
        opskrift, recipe ~ madplan, bagning
        madplan, meal plan ~ indkøbsliste, opskrift
        indkøbsliste, shopping list, indkøbsseddel ~ indkøb, madplan
        huskeliste, huskeseddel, tjekliste, to do, todo, to do list, checklist ~ opgave, plan
        pakkeliste, packing list ~ bagage, tjekliste
        kuffert, bagage, luggage, suitcase, baggage ~ rejse
        computer, bærbar, laptop, pc, bærbar computer ~ macbook, thinkpad
        telefon, mobil, phone, mobiltelefon, mobile phone, cell phone, smartphone ~ iphone, mobilabonnement
        fjernsyn, tv, television
        hund, dog ~ kæledyr, dyrlæge, hundeforsikring
        kat, cat ~ kæledyr, dyrlæge
        kæledyr, pet ~ dyrlæge
        dyrlæge, vet, veterinarian ~ kæledyr
        vaskeri, vasketid, vaskekælder, laundry ~ vaskemaskine
        kage, kager, cake, bagværk, brød, bread, boller ~ opskrift, bagning
        aftensmad, middag, dinner ~ opskrift, madplan
        frokost, lunch ~ madplan
        menu, menukort ~ mad
        nøgle, nøgler, key, keys ~ adgang
        opvaskemaskine, dishwasher
        vaskemaskine, washing machine ~ vask
        tørretumbler, tumble dryer
        køleskab, fridge, refrigerator ~ fryser
        fryser, dybfryser, freezer ~ køleskab
        ovn, oven ~ komfur
        komfur, stove, cooker, kogeplade, hob ~ ovn
        emhætte, cooker hood, extractor fan
        støvsuger, vacuum cleaner, vacuum, hoover
        kaffemaskine, coffee machine, coffee maker
        varmepumpe, heat pump ~ varme
        gasfyr, oliefyr, boiler ~ varme
        badeværelse, bathroom
        køkken, kitchen
        soveværelse, bedroom
        altan, balcony ~ terrasse
        kælder, basement, cellar
        vindue, vinduer, window, windows
        gulv, floor, flooring
        hegn, stakit, fence
        hæk, hedge
        skimmelsvamp, skimmel, mould, mold ~ fugt
        vandskade, water damage, lækage, leak
        vand, water ~ vandforsyning
        affald, skrald, rubbish, garbage, trash ~ renovation, sortering
        grill, barbecue, bbq
        værktøj, tools
        nabo, naboer, neighbour, neighbours, neighbor, neighbors
        sofa, couch
        høretelefoner, hovedtelefoner, headphones
        smykker, jewellery, jewelry
        morgenmad, breakfast
        suppe, soup ~ opskrift
        kylling, chicken
        linser, lentils, lentil
        småkager, cookies, biscuits ~ kage
        strikning, strikkeopskrift, knitting, knitting pattern
        wifi kode, wifi password, wifi code ~ wifi, kode, adgangskode
        kommune, municipality, city council
        bibliotek, library

        # Family
        mor, mother, mum, mom
        far, father, dad
        forældre, parents, parent
        søster, sister
        bror, brother
        datter, daughter
        bedstemor, mormor, farmor, grandmother, grandma, granny
        bedstefar, morfar, farfar, grandfather, grandpa, grandad
        tante, moster, aunt, auntie
        onkel, farbror, morbror, uncle
        fætter, kusine, cousin, cousins
        kæreste, girlfriend, boyfriend
        babysitter, børnepasning, childcare ~ pasning

        # Identity and health
        tand, tænder, tooth, teeth ~ tandlæge
        visdomstand, visdomstænder, wisdom tooth, wisdom teeth ~ tandlæge, tand
        øje, øjne, eye, eyes ~ øjenlæge, synsprøve
        skulder, skuldre, shoulder
        knæ, knee
        rygsmerter, ondt i ryggen, back pain, backache ~ fysioterapi
        smerte, smerter, pain
        blodtryk, blood pressure
        operation, kirurgi, surgery ~ hospital
        røntgen, røntgenbillede, x ray, xray ~ hospital
        ultralyd, ultrasound ~ graviditet
        mr scanning, mri scan, mri ~ hospital
        høreapparat, hearing aid
        høreprøve, hearing test
        synsprøve, eye test, eye exam ~ briller
        tandbøjle, dental braces ~ tandlæge
        apotek, pharmacy, chemist ~ medicin, recept
        indkaldelse, hospital appointment, appointment letter ~ hospital, undersøgelse
        ældre, elderly
        voksen, voksne, adult, adults
        astma, asthma
        feber, fever
        syg, sygdom, illness, sick, ill ~ sygemelding, sygedag
        sygemelding, sygedag, sick leave, sick note, sick day ~ syg, lægeerklæring
        graviditet, gravid, svangerskab, pregnancy, pregnant ~ jordemoder
        jordemoder, midwife ~ graviditet
        barsel, barselsorlov, parental leave, maternity leave, paternity leave ~ orlov
        orlov, leave of absence
        bopælsattest, proof of address, proof of residence, residence certificate ~ adresse, folkeregister
        udløbsdato, expiry date, expiration date ~ gyldig
        pas, passport ~ billedid, id kort
        id kort, legitimation, id card, identity card, billedid ~ pas, kørekort, sygesikringskort
        visum, visa ~ opholdstilladelse, rejse
        opholdstilladelse, arbejdstilladelse, residence permit, work permit ~ visum, udlændingestyrelsen
        statsborgerskab, indfødsret, citizenship ~ pas
        mitid, nemid ~ login, nøglekort
        kørekort, driving licence, driving license, driver's license, drivers license ~ kørebevis
        fødselsattest, dåbsattest, birth certificate, navneattest, navnebevis ~ attest
        vielsesattest, vielse, bryllup, marriage certificate, wedding ~ ægteskab, ægtepagt
        skilsmisse, divorce ~ ægteskab, bodeling
        ægtepagt, prenup, prenuptial agreement ~ ægteskab, særeje
        dødsattest, death certificate, begravelse, bisættelse, funeral ~ dødsbo, arv
        testamente, last will ~ arv, dødsbo
        arv, inheritance, dødsbo ~ testamente, skifteret
        barn, børn, child, children, kids ~ børnepenge
        børnehave, vuggestue, dagpleje, daginstitution, kindergarten, nursery, daycare ~ institution, pasning
        børnepenge, børneydelse, child benefit ~ barn, udbetaling danmark
        børnebidrag, child support ~ barn, skilsmisse
        samvær, samværsaftale, forældremyndighed, custody ~ barn
        vaccination, vaccine, vaccinationskort, coronapas, immunisation, immunization, jabs
        læge, doctor, lægebesøg, praktiserende læge ~ konsultation, klinik, patientjournal, sundhed, helbred
        lægeerklæring, lægeattest, friattest, medical certificate, doctor's note, doctors note ~ læge, doctor, attest
        henvisning, referral ~ læge, speciallæge, hospital
        hospital, sygehus ~ indkaldelse, patientjournal, operation
        patientjournal, sygejournal, medical record, medical records ~ læge, hospital
        medicin, medicine, medication ~ recept, apotek
        recept, prescription ~ medicin, apotek
        allergi, allergy, allergen, allergener ~ medicin
        brille, briller, glasses, kontaktlinser, optiker, optician ~ synsprøve
        blodprøve, blood test ~ blodprøvesvar, prøvesvar, laboratorium
        tandlæge, tandklinik, dentist ~ tandlægeregning, tandeftersyn
        fysioterapi, fysioterapeut, physiotherapy, physiotherapist, physio, genoptræning ~ øvelse, træning
        psykolog, psychologist, terapi, therapy, therapist, counselling, counsellor ~ henvisning
        sygesikring, sundhedskort, sygesikringskort, gult kort, gule kort, health card, health insurance card
        træning, workout, træningsprogram, træningsplan, fitness ~ løbeprogram
        maraton, marathon, løbeprogram ~ træning
        bøde, fine, bødeforlæg, parkeringsbøde, fartbøde, parking ticket, speeding ticket ~ parkeringsafgift, politi
        parkering, parking, parkeringstilladelse, p tilladelse, parkeringslicens, parking permit ~ parkeringsafgift, parkeringsbøde
        digital post, e boks, eboks, mit dk ~ brev
        advokat, lawyer, attorney, solicitor ~ retssag, stævning
        værnepligt, forsvarets dag, military service ~ forsvaret
        blåt sygesikringskort, blå sygesikring, ehic ~ rejseforsikring, sygesikring
        fysiske øvelser, stretching, udstrækning ~ øvelse, fysioterapi
        vægt, weight, diæt, diet, kostplan ~ træning

        slægtsforskning, slægt, stamtræ, stamtavle, family history, family tree, genealogy, ancestry ~ kirkebog
        autorisation, professional license, nursing license, medical license ~ license

        # Studies
        karakterudskrift, eksamensudskrift, karakterblad, karakteroversigt, transcript, transcript of records, grade transcript ~ karakterer, karakter, grades, eksamensbevis
        karakter, karakterer, grade, grades ~ karakterudskrift, eksamensudskrift, transcript
        studiebekræftelse, indskrivningsbekræftelse, enrolment, enrollment, proof of enrolment, proof of enrollment, confirmation of enrolment, letter of enrolment ~ studieaktiv, indskrivning
        optagelsesbrev, studieplads, admission, admission letter, letter of acceptance ~ optagelse, uddannelse
        merit, credit transfer, meritansøgning, forhåndsmerit ~ ects, udveksling
        dispensation, exemption ~ ansøgning
        studiekort, student card, student id ~ id kort
        universitet, university ~ uddannelse, studie
        uddannelse, education, study programme, degree ~ studie, studieordning
        rapport, report, projektrapport, project report ~ afhandling
        speciale, afhandling, thesis, kandidatspeciale, master thesis, dissertation ~ bachelorprojekt, rapport
        bachelorprojekt, bacheloropgave, bachelor thesis, bachelor project ~ speciale, afhandling
        semesterprojekt, semester project ~ projekt, rapport
        synopsis, synopse ~ problemformulering, eksamensoplæg
        disposition, outline, indholdsfortegnelse, table of contents ~ struktur
        essay, stil, opsats ~ aflevering, opgave
        resumé, sammendrag, sammenfatning, opsummering, summary, abstract ~ referat, konklusion
        litteraturliste, litteratur, literature, literature review, bibliography, reference list, kildeliste, referenceliste, bibliografi ~ kilder, artikler, pensum, bøger
        kilde, kilder, source, sources ~ litteraturliste, kildeliste
        pensum, pensumliste, reading list, bogliste, book list, læseplan, reading plan ~ litteratur, bøger, kursusplan
        bog, book, lærebog, grundbog, fagbog, studiebog, textbook, bøger, books ~ kapitel, pensum, bogliste
        artikel, article ~ tidsskrift
        bilag, appendix, appendiks, attachment
        analyse, analysis ~ undersøgelse
        undersøgelse, investigation ~ analyse, spørgeskema, resultater
        resultat, resultater, results ~ analyse, data
        brugertest, usability test, user test, user testing ~ interview
        risikoanalyse, risk analysis, risikovurdering, risk assessment ~ risiko, risk
        noter, note, notes, notater, notat, lecture notes, forelæsningsnoter ~ mødenoter
        formelsamling, formler, cheat sheet, cheatsheet, formula sheet ~ noter
        slides, præsentation, presentation, slideshow, slide deck ~ oplæg, fremlæggelse, .pptx, .ppt, .key, .odp
        fremlæggelse, oplæg ~ præsentation, slides, presentation, .pptx
        forelæsning, lecture ~ slides, undervisning, kursusgang
        lektion, lektioner, lesson, lessons ~ undervisning, kursus
        skole, school
        folkeskole, primary school, elementary school ~ skole
        karakterbog, school report ~ skole, karakterer
        fritidsordning, fritidshjem, after school club ~ skole
        skoleudflugt, lejrskole, school trip, field trip ~ skole, tur
        madpakke, packed lunch
        spejder, spejdere, scouts
        lærer, teacher
        bibliotekar, librarian
        forældremøde, parents evening, parent teacher meeting ~ skole
        undervisning, teaching ~ forelæsning, skema
        studieplan, study plan, læseplan, semesterplan ~ pensum, skema, tidsplan
        timetable, class schedule, kursusplan, lektionsplan, semesterplan ~ skema, kalender, undervisning
        lektier, homework, hjemmeopgave ~ opgave, aflevering
        opgaveregning, øvelsesopgaver, practice problems ~ opgave, øvelse
        facit, løsning, løsninger, solution, solutions, answer key ~ svar, opgave
        eksamenssæt, exam paper, past paper, past papers, old exam, prøveeksamen, mock exam ~ eksamen, exam
        reeksamen, resit ~ eksamen
        feedback, tilbagemelding ~ rettelse
        rettelse, rettelser, corrections, ændring, ændringer, changes ~ feedback, revision
        eksamen, exam, eksaminer ~ prøve, eksamenssæt, written exam, forsvar
        prøve, test ~ eksamen, exam
        eksamensplan, exam schedule, exam plan, eksamensskema ~ eksamen, exam
        eksamensbevis, diplom, diploma, degree certificate ~ studenterbevis, bevis, certificate, karakterudskrift
        studenterbevis, studentereksamen, high school diploma ~ eksamensbevis, gymnasium
        opgave, assignment, exercise, øvelse ~ aflevering, handin, hand in
        øve, øver, practice ~ øvelse, opgave, exercise
        aflevering, handin, hand in, submission, assignment ~ opgave
        semester, term
        gruppekontrakt, gruppeaftale, group contract, group agreement ~ samarbejdsaftale, samarbejdskontrakt
        problemformulering, problem statement, problem definition, research question ~ problem, synopsis, projektbeskrivelse
        projektbeskrivelse, project description, projektforslag, project proposal ~ problemformulering, projekt
        samarbejdsaftale, samarbejdskontrakt, cooperation agreement, collaboration agreement ~ samarbejde, aftale, kontrakt
        kravspecifikation, requirements, requirements specification ~ krav
        spørgeskema, survey, questionnaire, spørgeskemaundersøgelse ~ svar, besvarelser
        udveksling, exchange, udvekslingsophold, study abroad, exchange semester, udlandsophold ~ learning agreement
        studieordning, curriculum, academic regulations, study regulations ~ uddannelse, regler
        regler, rules, retningslinjer, guidelines, regulations, reglement ~ politik, vejledning
        politik, policy ~ regler, retningslinjer
        tidsplan, schedule, time plan, timeline, tidslinje, gantt ~ plan, kalender
        deadline, afleveringsfrist, due date ~ aflevering
        certifikat, certificate, kursusbevis, certification ~ bevis, diplom, kursus
        kursus, course, kurser, kurset, courses ~ modul, fag
        projekt, project
        sortering, sortere, sort, sorting ~ algoritme, algorithm, quicksort, mergesort
        algoritme, algorithm ~ datastruktur
        matematik, math, mathematics, maths
        statistik, statistics ~ sandsynlighed, probability
        database, databases ~ sql
        programmering, programming ~ kode
        tilmelding, sign up, registration ~ kursus
        persona, personas, brugerprofil
        ects, studiepoint, credits ~ merit, karakterudskrift
        mundtlig eksamen, oral exam, mundtlig prøve ~ eksamen, forsvar
        mindmap, mind map, brainstorm ~ idé
        logbog, dagbog, logbook, diary ~ log
        ugeplan, weekly plan ~ kalender, tidsplan
        kandidat, kandidatuddannelse, master ~ uddannelse, speciale
        datasæt, dataset, data set ~ data, .csv
        brugerhistorie, brugerhistorier, user story, user stories, use case, use cases ~ krav, kravspecifikation
        klassediagram, class diagram, uml ~ diagram
        databasediagram, er diagram ~ diagram, database
        arkitektur, architecture ~ design
        dokumentation, documentation ~ vejledning, readme
        testplan, test plan ~ test
        ændringslog, changelog, release notes ~ ændring

        # Travel and leisure
        billet, ticket ~ boardingkort, boardingpass, togbillet, flybillet
        boardingkort, boardingpass, boarding pass ~ billet, flybillet
        flybillet, plane ticket, flight ticket, air ticket ~ boardingpass, boardingkort, billet, flight, fly
        togbillet, train ticket ~ billet, tog
        togrejse, togtur, interrail, train trip ~ tog, rejse, rute
        koncertbillet, concert ticket, festivalbillet ~ billet, koncert, concert
        hotel ~ reservation, booking, overnatning
        overnatning, accommodation, airbnb, feriebolig, sommerhus, holiday home ~ hotel, booking
        booking, reservation, bestilling ~ bekræftelse
        bekræftelse, confirmation ~ booking
        tidsbestilling, appointment ~ indkaldelse, bekræftelse
        rejse, trip, travel, tur ~ rejseplan, itinerary
        rejseplan, rejseprogram, itinerary, travel plan ~ rejse, tur
        vandretur, campingtur, camping, hiking, hike ~ tur, pakkeliste
        jul, christmas, xmas
        fødselsdag, birthday ~ fest
        fest, party ~ invitation, gæsteliste
        deltagerliste, gæsteliste, guest list, participant list, tilmeldingsliste ~ deltagere, gæster
        tale, speech, festtale, bryllupstale
        konfirmation, barnedåb, christening ~ fest, invitation
        nytår, new year
        påske, easter
        forening, club, klub, association ~ medlem, vedtægter
        frivillig, volunteer, volunteering, frivilligt arbejde ~ forening
        gave, gift, present ~ ønskeliste, gaveønsker
        julegave, christmas gift ~ gaveønsker, ønskeliste
        ønskeliste, ønskeseddel, wish list, wishlist ~ gaveønsker
        ski, skitur, skiferie, ski trip
        invitation, indbydelse
        bestyrelse, board ~ bestyrelsesmøde
        bestyrelsesmøde, board meeting ~ bestyrelse, referat
        cykel, bike, bicycle ~ stelnummer
        cykelreparation, bike repair, bicycle repair ~ cykel, reparation
        dæk, vinterdæk, tyre, tyres, tire, tires
        færge, ferry ~ overfart
        lufthavn, airport ~ fly
        båd, boat
        motorcykel, motorbike, motorcycle
        campingvogn, caravan ~ camping
        vejhjælp, breakdown cover, roadside assistance ~ bil, forsikring
        billeje, lejebil, car hire, car rental, rental car ~ rejse, bil
        benzin, petrol, fuel, brændstof
        køreskole, køretime, driving lesson, driving lessons, driving school ~ kørekort
        køreprøve, teoriprøve, driving test, theory test ~ kørekort
        vandrerhjem, hostel ~ overnatning
        campingplads, campsite ~ camping
        håndbagage, hand luggage, cabin bag ~ bagage
        rejsekort, travel card
        bordplan, seating plan, table plan, seating chart ~ bryllup, gæsteliste
        mindetale, begravelsestale, eulogy ~ begravelse, tale
        polterabend, hen party, hen do, stag do, bachelorette party ~ bryllup
        kor, choir ~ sang
        sejlads, sailing ~ båd
        cykling, cycling ~ cykel
        digt, digte, poem, poems
        novelle, short story
        krydsord, krydsogtværs, crossword
        hytte, cabin ~ sommerhus
        sommerhus, summer house, holiday home, holiday cottage ~ feriebolig
        svømning, swimming ~ svømmehal
        svømmehal, swimming pool ~ svømning
        fodbold, football, soccer
        klaver, piano
        maleri, malerier, painting, paintings
        uge, uger, week, weeks
        bil, car, køretøj, vehicle ~ registreringsattest, nummerplade
        registreringsattest, vehicle registration, car registration, indregistrering, omregistrering ~ bil, nummerplade
        bilsyn, synsrapport, vehicle inspection, mot test, mot certificate ~ bil
        lejr, sommerlejr, camp, summer camp ~ spejder, deltagerliste
        rute, route, rejserute ~ rejseplan, kort
        fly, flyrejse, flight ~ flybillet, boardingkort
        landkort, bykort, map ~ kort, rute
        sangtekst, lyrics, node, noder, sheet music ~ sang, musik
        sangbog, songbook, sanghæfte ~ sang
        spil, game, games, brætspil
        turnering, tournament, kamp, match ~ hold
        julefrokost, christmas party ~ jul, fest
        koncert, concert, festival ~ koncertbillet
        ferieplan, ferieplaner, holiday plan ~ ferie, rejseplan

        # Files
        hjemmeside, website, webside, web site ~ web
        webhotel, hosting ~ domæne
        domæne, domain ~ webhotel, hosting
        logo ~ ikon, icon
        plakat, poster ~ flyer
        skærmbillede, screenshot, skærmklip, skærmdump, udklip, snip ~ capture
        skærmoptagelse, screen recording ~ optagelse
        optagelse, recording ~ .m4a, .mp4, .wav
        program, programmer, app, programme, software ~ installer, setup, .exe, .msi
        film, movie ~ .mp4, .mkv, .mov, .avi
        klip, clip, videoklip ~ video
        profilbillede, profile picture, headshot, portræt, portrait, selfie
        baggrundsbillede, skrivebordsbillede, baggrund, wallpaper, background, desktop background
        musik, music, sang, song ~ .mp3, .flac, .wav
        mail, email, e mail ~ .eml, .msg
        kalender, calendar ~ .ics
        skabelon, template
        kladde, udkast, draft
        oversættelse, translation
        oversigt, overview
        nyhedsbrev, newsletter
        adresseliste, contact list, kontaktliste, telefonliste ~ kontakt, adresse
        strategi, strategy
        installationsvejledning, installation guide, setup guide ~ vejledning, installation
        produktnøgle, product key, license key, aktiveringskode ~ licens
        licens, license, licence ~ aktiveringskode, produktnøgle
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
        skrifttype, skrifttyper, font, fonts
        mockup, wireframe, prototype, designforslag ~ design, skitse
        designguide, designmanual, brand guide, farvepalette, color palette ~ logo, design
        talebesked, voice memo, diktat ~ optagelse, .m4a
        opdatering, update
        åbningstider, opening hours
        """;

    private static readonly Dictionary<string, SearchTerm[]> ByWord = Build();

    /// <summary>Every word and phrase on the list, normalized.</summary>
    public static IReadOnlyCollection<string> All => ByWord.Keys;

    public static bool Knows(string word) => ByWord.ContainsKey(word);

    /// <summary>Other words for a normalized word or phrase, the closest first.</summary>
    public static IReadOnlyList<SearchTerm> For(string word) => ByWord.GetValueOrDefault(word, []);

    /// <summary>The word and those that mean the same, without the ones that are only related.</summary>
    public static HashSet<string> SameAs(string word) =>
        [word, .. For(word).Where(term => term.Weight >= SameMeaning).Select(term => term.Text)];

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

    /// <summary>The words between commas, normalized.</summary>
    public static string[] Read(string words) =>
    [
        .. words.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(word => word.StartsWith('.') ? word : string.Join(' ', TextNormalizer.Words(word))),
    ];
}
