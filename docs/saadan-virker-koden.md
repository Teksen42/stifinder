# Sådan virker koden

Her står, hvad der sker fra et spørgsmål til en fil på skærmen, hvorfor koden er delt, som den er, og hvad der er svagt.

Tallet efter et filnavn er linjen i den version, teksten er skrevet til (25. december 2026). Flytter koden sig, så søg på
navnet. De regler, programmet aldrig må bryde, står i [design.md](design.md). Farerne står i [trusselsmodel.md](trusselsmodel.md).

## Fra "find min lejekontrakt" til filen på skærmen

### Før du spørger: indekset

Et indeks er en liste, der er lavet på forhånd, så programmet ikke skal åbne alle filer, hver gang du søger.

1. [FileIndexer.cs:320](../src/Stifinder.Core/Indexing/FileIndexer.cs#L320) går mapperne igennem med
   [FolderScanner.cs:40](../src/Stifinder.Core/Indexing/FolderScanner.cs#L40). Navnene kan findes med det samme, også før teksten er læst.
2. Hver fil bliver læst i en anden proces, altså et program for sig:
   [ReadingHost.cs:45](../src/Stifinder.Core/Indexing/Reading/ReadingHost.cs#L45). Billeder og skannede sider læses af Windows' egen
   tekstgenkendelse.
3. CPR-numre bliver til `[CPR]`, før noget gemmes: [MaskedText.cs:25](../src/Stifinder.Core/Indexing/Reading/MaskedText.cs#L25).
4. [FileIndexer.cs:560](../src/Stifinder.Core/Indexing/FileIndexer.cs#L560) gemmer teksten i databasen. Tabellerne står i
   [IndexDatabase.cs:104](../src/Stifinder.Core/Indexing/IndexDatabase.cs#L104).

### Når du skriver

1. **Feltet.** Teksten i [SearchField.xaml:32](../src/Stifinder.App/Views/SearchField.xaml#L32) er bundet til `Question` i
   `SearchViewModel`. Hvert tegn kalder [SearchViewModel.cs:138](../src/Stifinder.App/ViewModels/SearchViewModel.cs#L138), som stopper den
   forrige søgning og venter 60 millisekunder, så der ikke søges midt i et ord.
2. **Den lokale søgning.** [SmartSearch.cs:31](../src/Stifinder.Core/Search/SmartSearch.cs#L31) sender spørgsmålet videre. Alt herfra
   til punkt 7 sker på din egen computer.
3. **Spørgsmålet bliver læst.** [QueryParser.cs:63](../src/Stifinder.Core/Search/QueryParser.cs#L63) skriver alt på én måde (små bogstaver, å
   som aa), tager tid og størrelse ud og fjerner fyldord. "find" og "min" forsvinder. Tilbage er "lejekontrakt". Er spørgsmålet
   på engelsk, læser [EnglishQuestion.cs:148](../src/Stifinder.Core/Search/EnglishQuestion.cs#L148) det i stedet og ser på ordenes plads.
4. **Ordet får slægtninge.** [QueryParser.cs:470](../src/Stifinder.Core/Search/QueryParser.cs#L470) giver det andre ord med
   en vægt: "lejekontrakt" tæller 1, "lejeaftale" og "lease" 0,9, "udlejer" 0,5. Ordene kommer fra
   [Synonyms.cs:184](../src/Stifinder.Core/Search/Synonyms.cs#L184).
5. **Beviserne findes.** [SearchEngine.cs:27](../src/Stifinder.Core/Search/SearchEngine.cs#L27) har alle navne i hukommelsen.
   [Ranking.Evidence.cs:79](../src/Stifinder.Core/Search/Ranking.Evidence.cs#L79) leder først i navnene og spørger så databasen om
   teksten: [Ranking.Evidence.cs:462](../src/Stifinder.Core/Search/Ranking.Evidence.cs#L462). Kun hvis ordet ikke findes, prøver den med
   stavefejl: [Ranking.Evidence.cs:509](../src/Stifinder.Core/Search/Ranking.Evidence.cs#L509).
6. **Filerne får point.** [Ranking.Order.cs:40](../src/Stifinder.Core/Search/Ranking.Order.cs#L40) lægger beviserne
   sammen. Et træf i navnet er mest værd, så mappen, så teksten. Sjældne ord tæller mere end almindelige. Nye filer får lidt
   ekstra. Tallene står samlet i [Ranking.cs:12](../src/Stifinder.Core/Search/Ranking.cs#L12).
7. **Hver fil får en forklaring.** [Ranking.Hits.cs:48](../src/Stifinder.Core/Search/Ranking.Hits.cs#L48) laver uddraget, de markerede ord og
   grunden. Den regner også ud, hvor godt filen passer. Er det bedste under 0,4, siger programmet, at intet passer godt:
   [Search.cs:86](../src/Stifinder.Core/Model/Search.cs#L86).
8. **Listen vises.** [SearchViewModel.cs:397](../src/Stifinder.App/ViewModels/SearchViewModel.cs#L397) lægger filerne i den liste, som
   `SearchView.xaml` tegner. Vælger du en fil, vises den ved siden af listen: [PreviewPane.xaml.cs:75](../src/Stifinder.Preview/PreviewPane.xaml.cs#L75).

### Når du trykker Enter

[SearchViewModel.cs:159](../src/Stifinder.App/ViewModels/SearchViewModel.cs#L159) åbner den fil, du har valgt, gennem
[MainViewModel.cs:171](../src/Stifinder.App/ViewModels/MainViewModel.cs#L171). Har du ikke valgt en, spørger den
[SmartSearch.cs:34](../src/Stifinder.Core/Search/SmartSearch.cs#L34). Uden en nøgle til Claude får du det lokale svar. Med en
nøgle bliver Claude spurgt to gange: først "hvad mener brugeren?", så "hvilken af de her højst 40 filer er det?". Det sker i
[SmartSearch.cs:77](../src/Stifinder.Core/Search/SmartSearch.cs#L77).

## Delene, og hvorfor de er skilt ad

```mermaid
flowchart LR
  App["App: vinduet"] --> Preview["Preview: viser en fil"]
  App --> Core["Core: søgning, indeks, oprydning, Claude"]
  Preview --> Core
  Cli["Cli: kommandolinje og måling"] --> Core
  Tests["Fem testprojekter"] -.-> App & Preview & Core & Cli
```

- **Core** kender ikke vinduet. Derfor kan søgning og oprydning prøves uden at åbne noget på skærmen.
- **App** er vinduet i WPF. Hver side har en `ViewModel`, som er sidens data og handlinger uden knapper og farver. Den kan
  prøves uden skærm. Alt samles i [Composition.cs:91](../src/Stifinder.App/Composition.cs#L91).
- **Preview** viser en fil. Den får en sti og ved intet om søgning eller indeks.
- **Cli** er de samme dele uden vindue. Den måler også søgningen og lader Claude Code spørge i indekset, kun for at læse.
- **Testene** er delt på samme måde. `Safety.Tests` prøver kun løfterne: intet slettes, intet overskrives, intet CPR gemmes.

## Ni valg, der betyder noget

"Andet valg" er det, man også kunne have gjort.

### 1. C# og WPF

- **Problem:** Programmet skal tæt på Windows: papirkurv, højreklikmenu, tekst i billeder, ikoner.
- **Valg:** C# på .NET 10 og WPF, Microsofts ældre, men stabile værktøj til vinduer.
- **Andet valg:** Et vindue bygget som en hjemmeside, eller WinUI, som er nyere.
- **Pris:** Det virker kun på Windows. Vinduet tegner tekst på én tråd, så lange tekster skal kortes af ([ForScreen.cs:11](../src/Stifinder.Preview/Readers/ForScreen.cs#L11)).

### 2. SQLite med tekstsøgning og ikke embeddings

- **Problem:** Søg i teksten i mange filer, mens brugeren skriver, uden internet.
- **Valg:** SQLite, en database i én fil. Dens del FTS5 er et stikordsregister: ord til filer
  ([IndexDatabase.cs:119](../src/Stifinder.Core/Indexing/IndexDatabase.cs#L119)).
- **Andet valg:** Embeddings. Det er rækker af tal, der siger, hvad en tekst handler om, så "bolig" ligger tæt på "lejlighed".
- **Pris:** Deler spørgsmål og fil ingen ord, går det galt. Af 14 omskrevne spørgsmål i målingen kom den rigtige fil først i ét.

### 3. Én måde at skrive på, og sammensatte ord deles

- **Problem:** "Håndbog", "haandbog" og "HÅNDBOG" er det samme ord. Dansk sætter ord sammen: "bilforsikring" er en slags forsikring.
- **Valg:** Både filer og spørgsmål går gennem [TextNormalizer.cs:43](../src/Stifinder.Core/Text/TextNormalizer.cs#L43). Lange ord deles i
  [DanishWords.cs:155](../src/Stifinder.Core/Search/DanishWords.cs#L155).
- **Andet valg:** En færdig sprogpakke eller en sprogmodel.
- **Pris:** Ordlisterne er skrevet i hånden og skal passes. Et ord, der ikke står der, får ingen andre ord med.

### 4. Journalen skrives før flytningen

- **Problem:** En oprydning skal kunne fortrydes, også når programmet stopper midt i den.
- **Valg:** En linje om flytningen bliver skrevet helt ned på disken, før filen flyttes:
  [TidyService.Run.cs:126](../src/Stifinder.Core/Tidy/TidyService.Run.cs#L126). Bagefter kommer en linje med "done".
- **Andet valg:** At skrive det hele til sidst. Det er hurtigere, men så er listen væk, når det går galt.
- **Pris:** Det tager lidt tid for hver fil, for programmet venter på disken.

### 5. To låse på papirkurven

- **Problem:** Windows sletter for altid, når en fil ikke kan være i papirkurven, eller når drevet ikke har en papirkurv.
- **Valg:** Programmet spørger først sig selv, om det kan gå galt:
  [RecycleGuard.cs:156](../src/Stifinder.Core/Windows/RecycleGuard.cs#L156). Siger Windows alligevel "det her bliver slettet",
  bliver det stoppet: [ShellFileOperation.cs:192](../src/Stifinder.Core/Windows/ShellFileOperation.cs#L192).
- **Andet valg:** At stole på Windows. Windows siger bare også "papirkurv" om filer, der er for store til den.
- **Pris:** Programmet siger nogle gange nej, hvor Windows ville have spurgt.

### 6. Fremmede filer læses i en proces for sig

- **Problem:** En ødelagt eller ondsindet PDF kan bruge al hukommelse eller aldrig blive færdig.
- **Valg:** En ekstra proces læser én fil ad gangen. Den må højst bruge 1,5 GB, og det er Windows selv, der holder grænsen
  ([ProcessJob.cs:30](../src/Stifinder.Core/Indexing/Reading/ProcessJob.cs#L30)). Efter 30 sekunder, eller 90 for billeder, bliver den stoppet
  ([IndexerOptions.cs:28](../src/Stifinder.Core/Indexing/IndexerOptions.cs#L28)). PDF-sider og billeder på skærmen tegnes på samme måde
  ([DrawingHost.cs:69](../src/Stifinder.Core/Drawing/DrawingHost.cs#L69)).
- **Andet valg:** At læse filerne i programmet selv. Det er enklere, men en tråd, der hænger, kan ikke stoppes sikkert.
- **Pris:** Mere kode. Det er heller ikke et fængsel: processen har stadig brugerens rettigheder.
  Kan den slet ikke startes, bliver filen læst i programmet selv.

### 7. CPR-numre skjules, før de gemmes

- **Problem:** Indekset samler tekst fra alle filer ét sted. Det må ikke blive en liste over CPR-numre.
- **Valg:** Databasen tager kun imod typen `MaskedText`, og den kan kun laves gennem [CprMasker.cs:45](../src/Stifinder.Core/Indexing/CprMasker.cs#L45).
  Glemmer nogen at skjule numrene, kan koden ikke oversættes.
- **Andet valg:** At kalde filteret hvert sted og huske det hver gang.
- **Pris:** Nogle ordrenumre bliver også skjult. Et CPR-nummer i et filnavn bliver i indekset, ellers kunne filen ikke åbnes.
  Numre med bogstaver, som nogle sygehuse bruger, bliver ikke genkendt.

### 8. Claude kun på Enter i søgningen, og kun navne

- **Problem:** Claude kan forstå mere end ordlister, men filerne er private, og hvert spørgsmål koster penge.
- **Valg:** I søgningen bliver Claude kun spurgt, når du trykker Enter. I oprydningen er der en kontakt, som er slukket fra start. Claude får spørgsmålet, filnavne, de sidste tre mapper, typen og
  datoen ([Prompts.cs:117](../src/Stifinder.Core/Ai/Prompts.cs#L117)). Uddrag af teksten sendes kun, hvis du slår det til. CPR-numre skjules også her.
- **Andet valg:** At sende teksten fra filerne. Det kunne give bedre svar, men så forlader indholdet computeren.
- **Pris:** Claude må gætte ud fra navne. Hedder filen `Scan_0042.pdf`, hjælper det ikke meget.

### 9. Søgningen måles med spørgsmål, den ikke er rettet til efter

- **Problem:** Det er let at gøre en søgning god til netop de spørgsmål, man selv prøver med.
- **Valg:** 200 opdigtede spørgsmål. 50 var låst og blev stillet én gang til sidst. Målingen ligger i [Measurement.cs:6](../src/Stifinder.Cli/Measuring/Measurement.cs#L6).
  Engelsk har sine egne 120 spørgsmål, og 60 af dem var låst.
- **Andet valg:** At prøve sig frem og sige, at det føles godt.
- **Pris:** Claude har skrevet både filer og spørgsmål, så tallene er sikkert lavere på en rigtig computer.

## Hvad der er svagt

- **Andre ord for det samme.** Når spørgsmålet og filen ikke deler ord, finder den sjældent filen uden Claude.
- **Hele sætninger på engelsk.** Den rigtige fil kommer først i 15 af 25 låste spørgsmål. Reglerne ser på ordenes plads og
  kender ikke meningen, så "prove where I live" finder ikke en bopælsattest.
- **Pointene er valgt i hånden.** Der er omkring 30 faste tal i `Ranking.cs`. De passer til de spørgsmål, der er øvet på.
- **Ikke prøvet i virkeligheden.** Claude er kun målt på opdigtede filer, og oprydningen med Claude kun prøvet med en stedfortræder.
  Installationen er prøvet på én computer, og OneDrive kun med filer, der er mærket, som om de ligger i skyen.
- **Fortryd kan tage den forkerte fil.** Har en ny fil med samme navn taget pladsen efter oprydningen, er det den, der flyttes
  tilbage. Den går ikke tabt, men det er ikke den rigtige.
- **Store filer.** `QueryParser.cs`, `FileIndexer.cs` og `Ranking.Evidence.cs` er på over 700 linjer hver og tager tid at læse.
- **Den samme størrelse kan stå på to måder** i listen og i visningen, fordi hver del har sin egen kode til at skrive den.

Det næste, der giver mening: bruge programmet i nogle uger og skrive de spørgsmål ned, det ikke kan svare på. Fortælle Claude,
hvornår ordene er fundet i filens tekst. Så måle, om embeddings på computeren hjælper på de svære spørgsmål, med de samme spørgsmål som nu.
