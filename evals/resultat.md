# Hvor god er søgningen?

Tallene viser, hvor ofte en rigtig fil er nummer 1, blandt de 3 første og blandt de 10 første.
MRR er gennemsnittet af 1 divideret med den rigtige fils plads, så 1,00 er bedst.

| Søgning | Spørgsmål | Nr. 1 | Top 3 | Top 10 | MRR |
|---|---:|---:|---:|---:|---:|
| Stifinder, udvikling | 80 | 91 % | 99 % | 100 % | 0,95 |
| Kun filnavne, uden fyldord, udvikling | 80 | 8 % | 8 % | 8 % | 0,08 |
| Kun filnavne, udvikling | 80 | 4 % | 4 % | 4 % | 0,04 |
| Stifinder, test | 40 | 98 % | 98 % | 100 % | 0,98 |
| Kun filnavne, uden fyldord, test | 40 | 5 % | 5 % | 5 % | 0,05 |
| Kun filnavne, test | 40 | 0 % | 0 % | 0 % | 0,00 |

**Begge dele, "udvikling" og "test", er nu brugt til at rette søgningen til efter.** Tallene siger derfor kun, om en ændring gør søgningen dårligere, og ikke hvor god den er. Det ærlige tal kommer fra evals/blind, som den, der retter søgningen, ikke har set.

Målt uden Claude på 500 opdigtede filer og mapper. De 40 spørgsmål i "test" var holdt for sig selv, indtil den første søgning var færdig. Dengang var den rigtige fil nummer 1 i 85 % af dem. Det er det sidste ærlige tal herfra. Siden er hverdagsord som "strøm" om en elregning kommet med i ordlisten, og det er en stor del af fremgangen.

Søgningen siger også, når intet passer godt. Det siger den ved 50 af 53 spørgsmål, som ingen af filerne svarer på, og fejlagtigt ved 7 af de 120, der har et svar. Grænsen er sat efter de samme spørgsmål, og på en rigtig computer med mange flere filer er der flere tilfældige træf, så dér vil den oftere tage fejl.

"Kun filnavne" kræver, at alle ord i spørgsmålet står i filnavnet, og viser den nyeste først. "Uden fyldord" hjælper den ved at fjerne ord som "find" og "min". Søgefeltet i Windows kan også finde tekst i filer, så det er ikke en måling af Windows.

Filer, spørgsmål, ordliste og søgning er lavet af den samme (en AI), og tallene er sikkert højere, end de vil være på en rigtig computer.

## Stifinder, udvikling

| Slags spørgsmål | Spørgsmål | Nr. 1 | Top 3 | Top 10 | MRR |
|---|---:|---:|---:|---:|---:|
| andre ord | 10 | 100 % | 100 % | 100 % | 1,00 |
| engelsk | 10 | 100 % | 100 % | 100 % | 1,00 |
| kun i teksten | 10 | 80 % | 100 % | 100 % | 0,88 |
| navn | 10 | 100 % | 100 % | 100 % | 1,00 |
| stavefejl | 10 | 100 % | 100 % | 100 % | 1,00 |
| tid | 10 | 90 % | 100 % | 100 % | 0,95 |
| type og sted | 10 | 100 % | 100 % | 100 % | 1,00 |
| vag | 10 | 60 % | 90 % | 100 % | 0,76 |

Spørgsmål, hvor den rigtige fil ikke var nummer 1:

| Nr. | Spørgsmål | Plads | Øverst stod |
|---|---|---|---|
| U23 | opsigelsen af mit job som tjener | 2 | Kontrakt tjener.pdf |
| U30 | svarene om deletaxa fra spørgeskemaet | 3 | Spørgeskema.docx |
| U40 | dokumenter jeg skrev efter 1. november | 2 | Todo.md |
| U72 | noget om hvad jeg tjener | 2 | Kontrakt tjener.pdf |
| U75 | hvad koster det at få lavet en hjemmeside hos mig | 2 | Tilbud hjemmeside Fjordby Cykler.pdf |
| U76 | hvor langt opsigelsesvarsel har jeg | 3 | Kontrakt_skabelon_freelance.docx |
| U79 | hvornår skal jeg på arbejde i december | 4 | Kontrakt Solsiden.pdf |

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
