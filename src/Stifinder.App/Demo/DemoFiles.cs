using System.Globalization;

namespace Stifinder.App.Demo;

/// <summary>The made-up files: a student with a messy downloads folder. No real people, and no numbers that look like CPR.</summary>
internal static class DemoFiles
{
    private static readonly DateTime Now = DateTime.UtcNow;

    // A few files have more than one line, so there is something to read in the preview.
    private static readonly Dictionary<string, string> More = new()
    {
        ["Aftale_underskrevet_v2 (1).pdf"] = Contract,
        ["Aftale_underskrevet_v2.pdf"] = Contract,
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
    };

    private const string Contract = """


        1. Stilling
        Medarbejderen ansættes som studentermedhjælper i serviceafdelingen.

        2. Arbejdstid
        Arbejdstiden er 15 timer om ugen og aftales for en måned ad gangen. I eksamensperioder kan den sættes ned.

        3. Løn
        Lønnen udbetales bagud den sidste bankdag i måneden. Der optjenes feriepenge efter ferieloven.

        4. Opsigelse
        I prøvetiden er varslet 14 dage. Derefter er det en måned til udgangen af en måned.

        5. Tavshedspligt
        Medarbejderen har tavshedspligt om kunder og systemer, også efter ansættelsen.
        """;

    public static void Fill(DemoWorld world)
    {
        // navn | alder i dage | størrelse i KB | tekst
        Put(world, @"Desktop", """
            Eksamensplan januar.xlsx|0.2|34|Algoritmer 11. januar, Databaser 15. januar, Systemudvikling 20. januar
            Indkøbsliste.txt|0.9|1|Havregryn, kaffe, rugbrød, batterier til røgalarmen
            Noter fra projektmøde.md|1.1|6|Vi flytter fristen for afsnit 5 til fredag. Kravene til søgningen skal skrives færdige først.
            Skærmbillede 2026-12-18 142233.png|7|412|
            Togbillet Aarhus.pdf|13|188|Billet København H til Aarhus H, afgang 12. december kl. 9.56, vogn 21 plads 64
            Præsentation projekteksamen.pptx|3.2|5230|Problemformulering, metode, krav, arkitektur, demo, konklusion
            """);
        Put(world, @"Downloads", """
            Aftale_underskrevet_v2 (1).pdf|21|842|Ansættelseskontrakt mellem Novafikt A/S og medarbejderen. Tiltrædelse 1. februar 2027. Prøvetiden er tre måneder.
            Aftale_underskrevet_v2.pdf|21.1|842|Ansættelseskontrakt mellem Novafikt A/S og medarbejderen. Tiltrædelse 1. februar 2027. Prøvetiden er tre måneder.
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
            """);
        Put(world, @"Documents\Job", """
            CV 2026.pdf|11|182|Studerende i softwareudvikling med erfaring fra tre semesterprojekter. C#, .NET, Java, SQL.
            CV 2026.docx|11|74|Studerende i softwareudvikling med erfaring fra tre semesterprojekter. C#, .NET, Java, SQL.
            Ansøgning studiemedhjælper.docx|52|38|Jeg søger stillingen, fordi jeg gerne vil arbejde med drift og support.
            Velkomstbrev Novafikt.pdf|19|210|Velkommen til Novafikt. Du møder kl. 9 den første dag. Husk billedlegitimation.
            Noter til samtale.md|33|4|Spørg om onboarding, hold og eksamensperiode.
            """);
        Put(world, @"Documents\Studie\3. semester\Databaser", """
            Aflevering 1 ER-diagram.pdf|66|420|Entiteter, relationer og kardinalitet for et bibliotek.
            Aflevering 2 SQL.sql|48|9|SELECT titel, COUNT(*) FROM udlaan GROUP BY titel
            Aflevering 3 normalisering.pdf|9.5|380|Tabellen er i tredje normalform, fordi alle attributter afhænger af nøglen.
            Eksamen 2025 med løsning.pdf|2.1|512|Opgave 4: Forklar forskellen på READ COMMITTED og SERIALIZABLE.
            Noter databaser.md|1.6|58|Et indeks gør opslag hurtige og skrivning langsommere.
            """);
        Put(world, @"Documents\Studie\3. semester\Algoritmer", """
            Eksamen 2024.pdf|8.4|298|Opgave 1: Bevis korrektheden af flettesortering med en invariant.
            Formelsamling.pdf|3.9|96|Master-sætningen, summer og logaritmer.
            Noter grafer.md|5.1|31|Bredde først finder korteste vej uden vægte.
            """);
        foreach (var (name, days) in new[] { ("P1 Vejrstation", 720), ("P2 Lektiecafé", 400), ("P3 Bookingsystem", 3), ("P10 Kladde", 60) })
        {
            Put(world, $@"Documents\Studie\Projekter\{name}", string.Create(CultureInfo.InvariantCulture, $"""
                Rapport.pdf|{days}|4200|Rapporten beskriver krav, design, implementering og test af systemet.
                Rapport.docx|{days + 0.4}|2900|Rapporten beskriver krav, design, implementering og test af systemet.
                Projektplan.xlsx|{days + 20}|61|Uge, opgave, ansvarlig og status
                """));
        }

        Put(world, @"Documents\Bolig", """
            Lejekontrakt værelse 312.pdf|208|1240|Lejekontrakt. Opsigelse sker skriftligt med tre måneders varsel.
            Indflytningsrapport.pdf|205|2210|Gulvet har en ridse ved vinduet. Væggene er nymalede.
            Forsikring indbo.pdf|190|330|Indboforsikring med en selvrisiko på 1.000 kr.
            """);
        Put(world, @"Pictures\Sommerferie 2026", string.Join('\n', Enumerable.Range(1, 48).Select(i => string.Create(CultureInfo.InvariantCulture, $"IMG_{1800 + i}.jpg|{158 + (i / 9.0)}|{3000 + (i * 37 % 1900)}|"))));
        Put(world, @"Pictures\Skærmbilleder", """
            Skærmbillede 2026-12-02 101412.png|23|640|
            Skærmbillede 2026-12-09 215530.png|16|388|
            Skærmbillede 2026-12-18 142233.png|7|412|
            """);
        Put(world, @"OneDrive\Delt med gruppen", """
            Mødeplan forår.xlsx|14|38|Ugedag, tid og lokale
            Gruppekontrakt.docx|95|44|Vi møder til tiden, melder afbud dagen før og holder hinanden orienteret.
            Referat vejledermøde 6.docx|8.8|29|Vejlederen foreslår at skære i afsnittet om metode.
            """);
        Cloud(world, @"OneDrive\Arkiv\Gymnasiet\SRP endelig.pdf", 1500, 2400);
        Cloud(world, @"OneDrive\Arkiv\Gymnasiet\Eksamensbevis.pdf", 1420, 680);

        Project(world, "boligradar", 0.05, "boligradar.slnx", "src|tests|docs", "README.md|3|Holder øje med nye boliger og skriver, når der er en, der passer.");
        Project(world, "madplan", 0.8, "package.json", "app|public|tests", "README.md|2|En madplan for ugen med indkøbsliste.");
        Project(world, "skakmotor", 4.2, "pom.xml", "src", "README.md|2|En skakmotor med alfa-beta-søgning.");
        Project(world, "vejrstation", 9.5, "requirements.txt", "station|data", "README.md|1|Læser temperatur og fugt fra en sensor på altanen.");
        Project(world, "rejsebudget-app", 17, "pubspec.yaml", "lib|android|ios", "README.md|1|Hold styr på udgifter på rejsen.");
        Project(world, "dotfiles", 41, "install.sh", "vim|git", "README.md|1|Mine indstillinger.");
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
