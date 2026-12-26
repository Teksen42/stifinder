# Sådan bruger du Stifinder

![Forsiden med søgefelt, projekter og de seneste filer](billeder/hjem.png)

Billederne er taget i programmets demo. Filerne og svaret fra Claude er opdigtede.
Vejledningen findes også [på engelsk](guide.md).

## Installér

Du skal have Windows 11 og .NET 10 SDK, for programmet bliver bygget på din egen computer.

1. Gå til [projektet på GitHub](https://github.com/Teksen42/stifinder), tryk på **Code**, og vælg **Download ZIP**.
2. Højreklik på ZIP-filen, og vælg **Pak alle ud**. Installationen virker ikke inde fra selve ZIP-filen.
3. Dobbeltklik på `Installer.cmd` i den nye mappe. Windows kan spørge, om du vil køre den, fordi den er hentet fra
   internettet.
4. Vælg, om du vil have en genvej på skrivebordet.

Første gang skal du være på nettet, og det tager et minut eller to. De dele, programmet bygges af, fylder knap 1 GB på
disken.

Programmet bliver kun installeret for dig, og det kræver ikke administrator. Vil du se, hvad der vil ske, før det sker,
så højreklik i projektets mappe, vælg **Åbn i Terminal**, og skriv:

```
.\Installer.cmd -Proev
```

Skal programmet opdateres, så hent den nye version, og dobbeltklik på `Installer.cmd` igen.

## Første gang

Stifinder læser dine filer én gang og gemmer det, den skal bruge for at finde dem. På en computer med 35.000 filer tog
det et kvarter. Du kan søge imens, men får først det hele med, når den er færdig.

Den læser Skrivebord, Dokumenter, Overførsler, Billeder og OneDrive, hvis du har dem. Du kan vælge andre mapper og holde
mapper ude under **Indstillinger**. Filer, der kun ligger i skyen, bliver ikke hentet. Dem finder den på navnet.

Vælger du et helt drev som `C:\`, springer den Windows, programmer og mapper som `.vscode` over. De kan fylde en million
filer, som du aldrig leder efter. Vil du søge i en af dem, så tilføj den mappe for sig.

## Dansk eller engelsk

Stifinder er på dansk fra start. Vil du have det på engelsk, så vælg **English** øverst under **Indstillinger**, og tryk på
**Open again now**. Så er vinduerne, højreklikmenuen og Claudes svar på engelsk. Du skifter tilbage samme sted. Du kan søge
på begge sprog, uanset hvad du har valgt.

## Find en fil

Tryk **Win+Shift+F** fra et hvilket som helst program, og skriv, som du ville sige det:

- `find min lejekontrakt`
- `ansøgning til studievejleder`
- `pdf'er fra sidste uge`
- `den største video`
- `regneark over 5 MB`

Den tåler stavefejl og leder både i filernes navne, mapper og tekst. Tekst i billeder og scannede PDF'er kan den også
læse. Når intet passer godt, siger den det og viser det, der ligner mest.

![Et svar med Claudes bedste bud øverst](billeder/svar.png)

Kender du stien, kan du sætte den ind i samme felt. Enter åbner den. Er der en fejl i den, viser Stifinder de filer og
mapper, der ligner mest, også når filen er flyttet.

## Åbn i VS Code, IntelliJ eller Claude Code

Projekterne på forsiden har en knap til hver. I listen kommer ikonerne frem, når du peger på en mappe. Ellers højreklikker
du på mappen. Du ser kun dem, du har installeret.

Claude Code er der to gange: Det orange ikon åbner appen, og det sorte åbner den i terminalen. Appen spørger selv, om den
må bruge mappen, før den går i gang.

![Menuen, når du højreklikker på en mappe](billeder/menu.png)

I Windows' egen Stifinder ligger punkterne under **Vis flere indstillinger**. De kan ligge fremme med det samme, hvis du
slår **Brug den klassiske højreklikmenu** til i Indstillinger. Det ændrer menuen for alle programmer og kan slås fra igen.

## Ryd op

Vælg **Ryd op**, og vælg en mappe. Først får du en plan. Fjern fluebenet ved det, der skal blive liggende, og tryk på
knappen, når planen er god. Har du sat en nøgle ind, kan Claude lave planen. Det gør den kun, når du slår **Med Claude** til
øverst på siden.

![En plan for mappen Overførsler](billeder/ryd-op-lys.png)

- Intet flyttes, før du trykker.
- Intet slettes for altid, og ingen fil bliver overskrevet.
- **Fortryd** lægger de flyttede filer tilbage. Mangler der noget, siger den hvad og hvorfor.
- Det, du selv har valgt at lægge i papirkurven, henter Fortryd ikke. Åbn papirkurven, højreklik på filen, og vælg
  **Gendan**.
- Filer, der er ændret inden for det seneste døgn, bliver liggende.

Prøv det første gang på en kopi af en lille mappe, og tryk Fortryd bagefter, så du har set, at det virker hos dig. Er
papirkurven næsten fuld, så tøm den først. Ellers siger Stifinder nej, fordi Windows kunne slette noget for altid.

## Brug Claude, hvis du vil

Stifinder virker uden Claude. Med Claude bliver den bedre til spørgsmål, hvor du bruger helt andre ord end dem, der står
i filen.

1. Lav en nøgle på [console.anthropic.com](https://console.anthropic.com), og sæt en grænse for forbruget.
2. Sæt nøglen ind under **Indstillinger**, og tryk på **Prøv nøglen**.

Brugen betales over din egen nøgle, og en claude.ai-plan er ikke det samme som en nøgle. Haiku 5.5 er valgt fra start, fordi
den er hurtigst og billigst. Du kan vælge Sonnet eller Opus i stedet.

Når du trykker Enter, sendes dit spørgsmål og navn, mappe, type og dato for de filer, der passer bedst. Rydder du op
med Claude, sendes mappens navn, navnene på mapperne i den, og filernes navn, type, størrelse og dato. Tekst fra
filerne sendes kun, når du søger, og kun hvis du selv slår det til. Tal, der ligner CPR-numre, bliver skjult først.
Filtret kan tage fejl, så hold mapper ude, hvis de aldrig må nævnes for andre.

## Det gemmer den om dig

Teksten fra dine filer ligger i `%LOCALAPPDATA%\Stifinder` på din egen computer. Den er ikke krypteret, så se efter i
Windows' indstillinger, at BitLocker eller enhedskryptering er slået til. CPR-numre bliver skjult i teksten, men filnavne
gemmes, som de er.

## Genveje

| Tast | Hvad den gør |
|---|---|
| Win+Shift+F | Åbner Stifinder fra alle programmer |
| Enter | Åbner filen |
| Ctrl+Enter | Viser filen i dens mappe |
| Mellemrum | Hurtigt kig på filen uden at åbne den |
| Alt+P | Viser eller skjuler forhåndsvisningen |
| F2 | Omdøber |
| Delete | Flytter til papirkurven |
| Ctrl+Shift+N | Laver en ny mappe |
| Ctrl+Shift+C | Kopierer stien |
| Ctrl+L | Skriv en sti |
| Alt+venstre, Alt+højre, Alt+op | Tilbage, frem og op |

F2, Delete, Ctrl+Shift+N, Ctrl+Shift+C og Alt+op virker, når du står i en mappe. I søgningen retter Delete i det, du har skrevet.

## Hvis noget driller

- **Den finder ikke en fil:** Se under Indstillinger, om mappen er med, og om der stadig læses filer.
- **Højreklikmenuen mangler:** Se under **Vis flere indstillinger**, eller slå menuen til i Indstillinger.
- **Genvejen virker ikke:** Et andet program bruger den måske. Vælg en anden i Indstillinger.
- **Alt ser forkert ud:** Tryk på **Læs alt igen** i Indstillinger. Dine filer bliver ikke rørt.

## Fjern Stifinder

Dobbeltklik på `Afinstaller.cmd`. Programmet, genvejene og højreklikmenuen bliver fjernet. Dine egne filer bliver ikke
rørt.
