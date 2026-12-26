using System.Globalization;
using static Stifinder.Core.Text.Speech;

namespace Stifinder.App.Demo;

/// <summary>
/// The made-up files: a student with a messy downloads folder, in the language of the program. No real people, and no
/// numbers that look like CPR.
/// </summary>
internal static class DemoFiles
{
    private static readonly DateTime Now = DateTime.UtcNow;

    // A few files have more than one line, so there is something to read in the preview.
    private static readonly Dictionary<string, string> More = new()
    {
        ["Aftale_underskrevet_v2 (1).pdf"] = Contract,
        ["Aftale_underskrevet_v2.pdf"] = Contract,
        ["Agreement_signed_v2 (1).pdf"] = EnglishContract,
        ["Agreement_signed_v2.pdf"] = EnglishContract,
        ["Holder øje med nye boliger og skriver, når der er en, der passer."] = """


            Sådan virker det
            Programmet henter nye annoncer hvert kvarter og sammenligner dem med dine ønsker: område, størrelse og husleje. Når en bolig passer, får du en besked med et link.

            Kom i gang
            dotnet run --project src/Boligradar

            Ønskerne står i ønsker.json. Der er et eksempel i docs.

            Mangler endnu
            - Et kort over de boliger, der er fundet
            - Besked på telefonen
            - Færre dubletter, når den samme bolig er på to sider
            """,
        ["Watches for new homes and writes when one of them fits."] = """


            How it works
            The program gets new listings every 15 minutes and compares them with what you want: area, size and rent. When a home fits, you get a message with a link.

            Get started
            dotnet run --project src/HousingRadar

            Your wishes are in wishes.json. There is an example in docs.

            Still missing
            - A map of the homes it has found
            - A message on the phone
            - Fewer duplicates when the same home is on two sites
            """,
        ["Noter databaser.md"] = """


            Indeks
            Et B-træ holder rækkerne sorteret, så databasen kan springe direkte til den rigtige side. Hver ny række skal også skrives i indekset.

            Normalformer
            1NF: én værdi i hvert felt.
            2NF: alt afhænger af hele nøglen.
            3NF: intet afhænger af andet end nøglen.

            Husk til eksamen
            Læs opgaven to gange, og tegn afhængighederne, før tabellen deles op.
            """,
        ["Notes databases.md"] = """


            Indexes
            A B-tree keeps the rows sorted, so the database can jump straight to the right page. Every new row has to be written to the index too.

            Normal forms
            1NF: one value in each field.
            2NF: everything depends on the whole key.
            3NF: nothing depends on anything but the key.

            Remember for the exam
            Read the question twice, and draw the dependencies before the table is split.
            """,
    };

    private const string Contract = """


        1. Stilling
        Medarbejderen ansættes som studentermedhjælper på lageret.

        2. Arbejdstid
        Arbejdstiden er 10 timer om ugen og aftales for en måned ad gangen. I eksamensperioder kan den sættes ned.

        3. Løn
        Lønnen udbetales bagud den sidste bankdag i måneden. Der optjenes feriepenge efter ferieloven.

        4. Opsigelse
        I prøvetiden er varslet 14 dage. Derefter er det en måned til udgangen af en måned.

        5. Tavshedspligt
        Medarbejderen har tavshedspligt om kunder og priser, også efter ansættelsen.
        """;

    private const string EnglishContract = """


        1. Position
        The employee is hired as a student assistant in the warehouse.

        2. Working hours
        The working hours are 10 hours a week and are agreed for a month at a time. They can be reduced in exam periods.

        3. Pay
        The pay is paid in arrears on the last banking day of the month. Holiday pay is earned under the Danish Holiday Act.

        4. Notice
        In the trial period the notice is 14 days. After that it is one month to the end of a month.

        5. Confidentiality
        The employee must keep customers and prices confidential, also after leaving the job.
        """;

    /// <summary>The names the pictures and the tests ask for.</summary>
    public static string Housing => Say("boligradar", "housing-radar");

    public static string Chess => Say("skakmotor", "chess-engine");

    public static string DatabaseFolder => Say(@"Documents\Studie\3. semester\Databaser", @"Documents\Studies\3rd semester\Databases");

    public static string ReportFolder => Say(@"Documents\Studie\Projekter", @"Documents\Studies\Projects");

    public static void Fill(DemoWorld world)
    {
        // name | age in days | size in KB | text
        Put(world, @"Desktop", Say(
            """
            Eksamensplan januar.xlsx|0.2|34|Algoritmer 11. januar, Databaser 15. januar, Systemudvikling 20. januar
            Indkøbsliste.txt|0.9|1|Havregryn, kaffe, rugbrød, batterier til røgalarmen
            Noter fra projektmøde.md|1.1|6|Vi flytter fristen for afsnit 5 til fredag. Kravene til søgningen skal skrives færdige først.
            Skærmbillede 2026-12-18 142233.png|7|412|
            Togbillet Aarhus.pdf|13|188|Billet København H til Aarhus H, afgang 12. december kl. 9.56, vogn 21 plads 64
            Præsentation projekteksamen.pptx|3.2|5230|Problemformulering, metode, krav, arkitektur, demo, konklusion
            """,
            """
            Exam plan January.xlsx|0.2|34|Algorithms 11 January, Databases 15 January, Software Development 20 January
            Shopping list.txt|0.9|1|Oats, coffee, rye bread, batteries for the smoke alarm
            Notes from project meeting.md|1.1|6|We move the deadline for section 5 to Friday. The requirements for the search have to be written first.
            Screenshot 2026-12-18 142233.png|7|412|
            Train ticket Aarhus.pdf|13|188|Ticket Copenhagen to Aarhus, departure 12 December at 9.56, coach 21 seat 64
            Presentation project exam.pptx|3.2|5230|Problem statement, method, requirements, architecture, demo, conclusion
            """));
        Put(world, @"Downloads", Say(
            """
            Aftale_underskrevet_v2 (1).pdf|21|842|Ansættelseskontrakt mellem Novafikt A/S og medarbejderen. Tiltrædelse 1. marts 2027. Prøvetiden er tre måneder.
            Aftale_underskrevet_v2.pdf|21.1|842|Ansættelseskontrakt mellem Novafikt A/S og medarbejderen. Tiltrædelse 1. marts 2027. Prøvetiden er tre måneder.
            faktura_81723.pdf|2.4|96|Faktura for skærmarm og HDMI-kabel. I alt 548,00 kr. Betalt med kort.
            Kvittering kaffemaskine.pdf|34|120|Kvittering. To års reklamationsret. Gem kvitteringen.
            lønseddel november 2026.pdf|24|88|Lønseddel for november 2026. Timeløn, feriepenge og ATP. Udbetalt den 30. november.
            lønseddel oktober 2026.pdf|55|88|Lønseddel for oktober 2026. Timeløn, feriepenge og ATP. Udbetalt den 31. oktober.
            lønseddel september 2026.pdf|85|87|Lønseddel for september 2026. Timeløn, feriepenge og ATP.
            Øvelse 9 løsning.pdf|4.2|310|Balancerede træer. Vis at højden højst er 2 log n.
            Øvelse 10 opgaver.pdf|4.1|264|Grafer. Find den korteste vej med Dijkstras algoritme.
            Slides uge 50 normalisering.pptx|9|3410|Tredje normalform. Funktionelle afhængigheder. Tabsfri opdeling.
            Slides uge 49 transaktioner.pptx|16|2980|ACID, låse og isolationsniveauer.
            Vaskemaskine brugsanvisning.pdf|120|6100|Rengør filteret hver tredje måned.
            Lejekontrakt kollegium.pdf|210|1240|Lejekontrakt for værelse på kollegiet. Husleje betales den første hverdag i måneden.
            boliger_2026.csv|12|9120|postnummer;kvadratmeter;pris;opført
            VSCodeUserSetup-x64.exe|46|98200|
            python-3.14.1-amd64.exe|70|27800|
            obs-studio-31.exe|64|148200|
            node-v24.msi|88|31900|
            projekt-aflevering.zip|3.3|18400|
            projekt-aflevering (1).zip|3.2|18400|
            Fontpakke.zip|101|7200|
            IMG_2291.jpg|18|3890|
            IMG_2292.jpg|18|4120|
            IMG_2293.jpg|18|3960|
            IMG_2307.jpg|5.4|4410|
            Skærmoptagelse prototype.mp4|6.5|84300|
            forelæsning 12 lyd.m4a|15|41200|
            Kursusbeskrivelse databaser.docx|97|64|Kurset dækker relationelle databaser, SQL, normalisering og transaktioner.
            CV udkast.docx|38|72|Studerende i softwareudvikling. C#, Java, TypeScript og SQL.
            Budget efterår.xlsx|29|41|Husleje, mad, transport, telefon og opsparing
            årsopgørelse 2025.pdf|270|140|Årsopgørelse for 2025 fra Skattestyrelsen. Overskydende skat udbetales i april.
            """,
            """
            Agreement_signed_v2 (1).pdf|21|842|Employment contract between Novafikt A/S and the employee. Starts 1 March 2027. The trial period is three months.
            Agreement_signed_v2.pdf|21.1|842|Employment contract between Novafikt A/S and the employee. Starts 1 March 2027. The trial period is three months.
            invoice_81723.pdf|2.4|96|Invoice for a monitor arm and an HDMI cable. DKK 548.00 in total. Paid by card.
            Receipt coffee machine.pdf|34|120|Receipt. Two years to complain. Keep the receipt.
            payslip November 2026.pdf|24|88|Payslip for November 2026. Hourly pay, holiday pay and pension. Paid on 30 November.
            payslip October 2026.pdf|55|88|Payslip for October 2026. Hourly pay, holiday pay and pension. Paid on 31 October.
            payslip September 2026.pdf|85|87|Payslip for September 2026. Hourly pay, holiday pay and pension.
            Exercise 9 solution.pdf|4.2|310|Balanced trees. Show that the height is at most 2 log n.
            Exercise 10 questions.pdf|4.1|264|Graphs. Find the shortest path with Dijkstra's algorithm.
            Slides week 50 normalisation.pptx|9|3410|Third normal form. Functional dependencies. Lossless decomposition.
            Slides week 49 transactions.pptx|16|2980|ACID, locks and isolation levels.
            Washing machine manual.pdf|120|6100|Clean the filter every third month.
            Lease student housing.pdf|210|1240|Lease for a room in student housing. The rent is paid on the first working day of the month.
            housing_2026.csv|12|9120|postcode;square metres;price;built
            VSCodeUserSetup-x64.exe|46|98200|
            python-3.14.1-amd64.exe|70|27800|
            obs-studio-31.exe|64|148200|
            node-v24.msi|88|31900|
            project-hand-in.zip|3.3|18400|
            project-hand-in (1).zip|3.2|18400|
            Font pack.zip|101|7200|
            IMG_2291.jpg|18|3890|
            IMG_2292.jpg|18|4120|
            IMG_2293.jpg|18|3960|
            IMG_2307.jpg|5.4|4410|
            Screen recording prototype.mp4|6.5|84300|
            lecture 12 audio.m4a|15|41200|
            Course description databases.docx|97|64|The course covers relational databases, SQL, normalisation and transactions.
            CV draft.docx|38|72|Student of software engineering. C#, Java, TypeScript and SQL.
            Budget autumn.xlsx|29|41|Rent, food, transport, phone and savings
            tax statement 2025.pdf|270|140|Tax statement for 2025. The refund is paid in April.
            """));
        Put(world, @"Documents\Job", Say(
            """
            CV 2026.pdf|11|182|Studerende i softwareudvikling med erfaring fra tre semesterprojekter. C#, .NET, Java, SQL.
            CV 2026.docx|11|74|Studerende i softwareudvikling med erfaring fra tre semesterprojekter. C#, .NET, Java, SQL.
            Ansøgning studiemedhjælper.docx|52|38|Jeg søger stillingen, fordi jeg gerne vil arbejde med drift og support.
            Velkomstbrev Novafikt.pdf|19|210|Velkommen til Novafikt. Du møder kl. 9 den første dag. Husk billedlegitimation.
            Noter til samtale.md|33|4|Spørg om onboarding, hold og eksamensperiode.
            """,
            """
            CV 2026.pdf|11|182|Student of software engineering with experience from three semester projects. C#, .NET, Java, SQL.
            CV 2026.docx|11|74|Student of software engineering with experience from three semester projects. C#, .NET, Java, SQL.
            Application student assistant.docx|52|38|I am applying because I would like to work with operations and support.
            Welcome letter Novafikt.pdf|19|210|Welcome to Novafikt. You start at 9 on the first day. Bring a photo ID.
            Notes for interview.md|33|4|Ask about onboarding, the team and the exam period.
            """));
        Put(world, DatabaseFolder, Say(
            """
            Aflevering 1 ER-diagram.pdf|66|420|Entiteter, relationer og kardinalitet for et bibliotek.
            Aflevering 2 SQL.sql|48|9|SELECT titel, COUNT(*) FROM udlaan GROUP BY titel
            Aflevering 3 normalisering.pdf|9.5|380|Tabellen er i tredje normalform, fordi alle attributter afhænger af nøglen.
            Eksamen 2025 med løsning.pdf|2.1|512|Opgave 4: Forklar forskellen på READ COMMITTED og SERIALIZABLE.
            Noter databaser.md|1.6|58|Et indeks gør opslag hurtige og skrivning langsommere.
            """,
            """
            Hand-in 1 ER diagram.pdf|66|420|Entities, relations and cardinality for a library.
            Hand-in 2 SQL.sql|48|9|SELECT title, COUNT(*) FROM loans GROUP BY title
            Hand-in 3 normalisation.pdf|9.5|380|The table is in third normal form, because every attribute depends on the key.
            Exam 2025 with solution.pdf|2.1|512|Question 4: Explain the difference between READ COMMITTED and SERIALIZABLE.
            Notes databases.md|1.6|58|An index makes lookups fast and writing slower.
            """));
        Put(world, Say(@"Documents\Studie\3. semester\Algoritmer", @"Documents\Studies\3rd semester\Algorithms"), Say(
            """
            Eksamen 2024.pdf|8.4|298|Opgave 1: Bevis korrektheden af flettesortering med en invariant.
            Formelsamling.pdf|3.9|96|Master-sætningen, summer og logaritmer.
            Noter grafer.md|5.1|31|Bredde først finder korteste vej uden vægte.
            """,
            """
            Exam 2024.pdf|8.4|298|Question 1: Prove that merge sort is correct with an invariant.
            Formulas.pdf|3.9|96|The master theorem, sums and logarithms.
            Notes graphs.md|5.1|31|Breadth first finds the shortest path without weights.
            """));
        foreach (var (name, days) in new[]
        {
            (Say("P1 Vejrstation", "P1 Weather station"), 720),
            (Say("P2 Lektiecafé", "P2 Homework café"), 400),
            (Say("P3 Bookingsystem", "P3 Booking system"), 3),
            (Say("P10 Kladde", "P10 Draft"), 60),
        })
        {
            Put(world, Path.Combine(ReportFolder, name), Say(
                $"""
                Rapport.pdf|{days}|4200|Rapporten beskriver krav, design, implementering og test af systemet.
                Rapport.docx|{days}.4|2900|Rapporten beskriver krav, design, implementering og test af systemet.
                Projektplan.xlsx|{days + 20}|61|Uge, opgave, ansvarlig og status
                """,
                $"""
                Report.pdf|{days}|4200|The report describes requirements, design, implementation and test of the system.
                Report.docx|{days}.4|2900|The report describes requirements, design, implementation and test of the system.
                Project plan.xlsx|{days + 20}|61|Week, task, person and status
                """));
        }

        Put(world, Say(@"Documents\Bolig", @"Documents\Housing"), Say(
            """
            Lejekontrakt værelse 312.pdf|208|1240|Lejekontrakt. Opsigelse sker skriftligt med tre måneders varsel.
            Indflytningsrapport.pdf|205|2210|Gulvet har en ridse ved vinduet. Væggene er nymalede.
            Forsikring indbo.pdf|190|330|Indboforsikring med en selvrisiko på 1.000 kr.
            """,
            """
            Lease room 312.pdf|208|1240|Lease. Notice is given in writing three months ahead.
            Move-in report.pdf|205|2210|The floor has a scratch by the window. The walls are newly painted.
            Contents insurance.pdf|190|330|Contents insurance with an excess of DKK 1,000.
            """));
        Put(world, Say(@"Pictures\Sommerferie 2026", @"Pictures\Summer holiday 2026"), string.Join('\n', Enumerable.Range(1, 48).Select(i => string.Create(CultureInfo.InvariantCulture, $"IMG_{1800 + i}.jpg|{158 + (i / 9.0)}|{3000 + (i * 37 % 1900)}|"))));
        Put(world, Say(@"Pictures\Skærmbilleder", @"Pictures\Screenshots"), Say(
            """
            Skærmbillede 2026-12-02 101412.png|23|640|
            Skærmbillede 2026-12-09 215530.png|16|388|
            Skærmbillede 2026-12-18 142233.png|7|412|
            """,
            """
            Screenshot 2026-12-02 101412.png|23|640|
            Screenshot 2026-12-09 215530.png|16|388|
            Screenshot 2026-12-18 142233.png|7|412|
            """));
        Put(world, Say(@"OneDrive\Delt med gruppen", @"OneDrive\Shared with the group"), Say(
            """
            Mødeplan forår.xlsx|14|38|Ugedag, tid og lokale
            Gruppekontrakt.docx|95|44|Vi møder til tiden, melder afbud dagen før og holder hinanden orienteret.
            Referat vejledermøde 6.docx|8.8|29|Vejlederen foreslår at skære i afsnittet om metode.
            """,
            """
            Meeting plan spring.xlsx|14|38|Weekday, time and room
            Group agreement.docx|95|44|We are on time, cancel the day before and keep each other posted.
            Minutes supervisor meeting 6.docx|8.8|29|The supervisor suggests cutting the section on method.
            """));
        Cloud(world, Say(@"OneDrive\Arkiv\Gymnasiet\SRP endelig.pdf", @"OneDrive\Archive\High school\Final paper.pdf"), 1500, 2400);
        Cloud(world, Say(@"OneDrive\Arkiv\Gymnasiet\Eksamensbevis.pdf", @"OneDrive\Archive\High school\Diploma.pdf"), 1420, 680);

        Project(world, Housing, 0.05, Housing + ".slnx", "src|tests|docs", "README.md|3|" + Say("Holder øje med nye boliger og skriver, når der er en, der passer.", "Watches for new homes and writes when one of them fits."));
        Project(world, Say("madplan", "meal-plan"), 0.8, "package.json", "app|public|tests", "README.md|2|" + Say("En madplan for ugen med indkøbsliste.", "A meal plan for the week with a shopping list."));
        Project(world, Chess, 4.2, "pom.xml", "src", "README.md|2|" + Say("En skakmotor med alfa-beta-søgning.", "A chess engine with alpha-beta search."));
        Project(world, Say("vejrstation", "weather-station"), 9.5, "requirements.txt", "station|data", "README.md|1|" + Say("Læser temperatur og fugt fra en sensor på altanen.", "Reads temperature and humidity from a sensor on the balcony."));
        Project(world, Say("rejsebudget-app", "travel-budget-app"), 17, "pubspec.yaml", "lib|android|ios", "README.md|1|" + Say("Hold styr på udgifter på rejsen.", "Keep track of the money on a trip."));
        Project(world, "dotfiles", 41, "install.sh", "vim|git", "README.md|1|" + Say("Mine indstillinger.", "My settings."));
        world.Add(new DemoNode(DemoWorld.User + @"\Desktop\desktop.ini", false, 282, Now.AddDays(-300), IsHidden: true));
        world.Add(new DemoNode(@"C:\Program Files", true, 0, Now.AddDays(-30)));
        world.Add(new DemoNode(@"C:\Windows", true, 0, Now.AddDays(-9)));
    }

    private static void Put(DemoWorld world, string folder, string lines)
    {
        foreach (var line in lines.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.Split('|');
            var kilobytes = long.Parse(parts[2], CultureInfo.InvariantCulture);
            world.Add(new DemoNode(
                Path.Combine(DemoWorld.User, folder, parts[0]),
                false,
                (kilobytes * 1024) - (parts[0].Length * 7),
                Ago(double.Parse(parts[1], CultureInfo.InvariantCulture), parts[0]),
                parts[3].Length > 0 ? parts[3] + More.GetValueOrDefault(parts[0]) : null));
        }
    }

    private static void Cloud(DemoWorld world, string path, double days, long kilobytes) =>
        world.Add(new DemoNode(Path.Combine(DemoWorld.User, path), false, kilobytes * 1024, Now.AddDays(-days), IsCloudOnly: true));

    private static void Project(DemoWorld world, string name, double days, string projectFile, string folders, string readme)
    {
        var root = Path.Combine(DemoWorld.User, @"Documents\GitHub", name);
        world.Add(new DemoNode(root, true, 0, Ago(days, name)));
        world.Add(new DemoNode(Path.Combine(root, ".git"), true, 0, Ago(days, name), IsHidden: true));
        foreach (var folder in folders.Split('|'))
        {
            world.Add(new DemoNode(Path.Combine(root, folder), true, 0, Ago(days, folder)));
        }

        var parts = readme.Split('|');
        world.Add(new DemoNode(Path.Combine(root, parts[0]), false, 2048, Ago(days + 1, parts[2]), parts[2] + More.GetValueOrDefault(parts[2])));
        world.Add(new DemoNode(Path.Combine(root, projectFile), false, 1400, Ago(days, name)));
        world.Add(new DemoNode(Path.Combine(root, ".gitignore"), false, 310, Ago(days + 20, name)));
    }

    /// <summary>Some days ago, at a time of the day when people are awake. The name decides the time, so it is the same every time.</summary>
    private static DateTime Ago(double days, string name)
    {
        var time = Now.AddDays(-days);
        if (days < 1)
        {
            return time;
        }

        var minutes = name.Aggregate(17, (sum, letter) => ((sum * 31) + letter) % 780);
        return time.ToLocalTime().Date.AddHours(8.5).AddMinutes(minutes).ToUniversalTime();
    }
}
