# Hvor god er søgningen?

Tallene viser, hvor ofte en rigtig fil er nummer 1, blandt de 3 første og blandt de 10 første.
MRR er gennemsnittet af 1 divideret med den rigtige fils plads, så 1,00 er bedst.

| Søgning | Spørgsmål | Nr. 1 | Top 3 | Top 10 | MRR |
|---|---:|---:|---:|---:|---:|
| Stifinder, udvikling | 140 | 91 % | 99 % | 99 % | 0,95 |
| Kun filnavne, uden fyldord, udvikling | 140 | 4 % | 4 % | 4 % | 0,04 |
| Kun filnavne, udvikling | 140 | 2 % | 2 % | 2 % | 0,02 |
| Stifinder, test | 40 | 98 % | 98 % | 100 % | 0,98 |
| Kun filnavne, uden fyldord, test | 40 | 5 % | 5 % | 5 % | 0,05 |
| Kun filnavne, test | 40 | 0 % | 0 % | 0 % | 0,00 |

**Begge dele, "udvikling" og "test", er nu brugt til at rette søgningen til efter.** Tallene siger derfor kun, om en ændring gør søgningen dårligere, og ikke hvor god den er. Det ærlige tal kommer fra evals/blind, som den, der retter søgningen, ikke har set.

Målt uden Claude på 500 opdigtede filer og mapper. De 40 spørgsmål i "test" var holdt for sig selv, indtil den første søgning var færdig. Dengang var den rigtige fil nummer 1 i 85 % af dem. Det er det sidste ærlige tal herfra. Siden er hverdagsord som "strøm" om en elregning kommet med i ordlisten, og det er en stor del af fremgangen.

60 af spørgsmålene i "udvikling" kom til senere. De handler om størrelse, mapper, steder, tid og andre ord, for dem klarede søgningen dårligst. De er taget med faste spring fra en bunke på 262, som søgningen er rettet til efter, så også dem, den ikke kan, er med.

Søgningen siger også, når intet passer godt. Det siger den ved 50 af 53 spørgsmål, som ingen af filerne svarer på, og fejlagtigt ved 16 af de 180, der har et svar. Grænsen er sat efter de samme spørgsmål, og på en rigtig computer med mange flere filer er der flere tilfældige træf, så dér vil den oftere tage fejl.

"Kun filnavne" kræver, at alle ord i spørgsmålet står i filnavnet, og viser den nyeste først. "Uden fyldord" hjælper den ved at fjerne ord som "find" og "min". Søgefeltet i Windows kan også finde tekst i filer, så det er ikke en måling af Windows.

Filer, spørgsmål, ordliste og søgning er lavet af den samme (en AI), og tallene er sikkert højere, end de vil være på en rigtig computer.

## Stifinder, udvikling

| Slags spørgsmål | Spørgsmål | Nr. 1 | Top 3 | Top 10 | MRR |
|---|---:|---:|---:|---:|---:|
| andre ord | 20 | 85 % | 100 % | 100 % | 0,93 |
| engelsk | 10 | 100 % | 100 % | 100 % | 1,00 |
| kun i teksten | 10 | 80 % | 100 % | 100 % | 0,88 |
| mappe | 15 | 80 % | 93 % | 93 % | 0,86 |
| navn | 10 | 100 % | 100 % | 100 % | 1,00 |
| stavefejl | 10 | 100 % | 100 % | 100 % | 1,00 |
| sted | 10 | 100 % | 100 % | 100 % | 1,00 |
| størrelse | 15 | 100 % | 100 % | 100 % | 1,00 |
| tid | 20 | 95 % | 100 % | 100 % | 0,98 |
| type og sted | 10 | 100 % | 100 % | 100 % | 1,00 |
| vag | 10 | 60 % | 100 % | 100 % | 0,78 |

Spørgsmål, hvor den rigtige fil ikke var nummer 1:

| Nr. | Spørgsmål | Plads | Øverst stod |
|---|---|---|---|
| U23 | opsigelsen af mit job som tjener | 2 | Kontrakt tjener.pdf |
| U30 | svarene om deletaxa fra spørgeskemaet | 3 | Spørgeskema.docx |
| U40 | dokumenter jeg skrev efter 1. november | 2 | Todo.md |
| U72 | noget om hvad jeg tjener | 2 | Kontrakt tjener.pdf |
| U75 | hvad koster det at få lavet en hjemmeside hos mig | 2 | Tilbud hjemmeside Fjordby Cykler.pdf |
| U76 | hvor langt opsigelsesvarsel har jeg | 3 | Kontrakt_skabelon_freelance.docx |
| U79 | hvornår skal jeg på arbejde i december | 2 | Vagtplan jul.xlsx |
| N20 | mappen med papirer om min lejlighed | 2 | Papirer |
| N28 | hvor gemmer jeg ting fra lægen | ikke fundet | Tandlæge overslag.pdf |
| N30 | java kortspillet | 3 | RideMatcher.kt |
| N54 | priser for hjemmesider | 2 | Tilbud hjemmeside Fjordby Cykler.pdf |
| N56 | testresultater fra brugerne | 2 | index.html |
| N57 | opstart i nyt job tjekliste | 2 | Opstartsmøde referat.docx |

## Stifinder, test

| Slags spørgsmål | Spørgsmål | Nr. 1 | Top 3 | Top 10 | MRR |
|---|---:|---:|---:|---:|---:|
| andre ord | 5 | 100 % | 100 % | 100 % | 1,00 |
| engelsk | 5 | 100 % | 100 % | 100 % | 1,00 |
| kun i teksten | 5 | 100 % | 100 % | 100 % | 1,00 |
| navn | 5 | 100 % | 100 % | 100 % | 1,00 |
| stavefejl | 5 | 100 % | 100 % | 100 % | 1,00 |
| tid | 5 | 100 % | 100 % | 100 % | 1,00 |
| type og sted | 5 | 100 % | 100 % | 100 % | 1,00 |
| vag | 5 | 80 % | 80 % | 100 % | 0,84 |

Spørgsmål, hvor den rigtige fil ikke var nummer 1:

| Nr. | Spørgsmål | Plads | Øverst stod |
|---|---|---|---|
| T39 | det jeg skulle lave til den nye kunde med yoga | 5 | Kundeliste.xlsx |
