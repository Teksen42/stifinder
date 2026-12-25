# Hvor god er søgningen?

Tallene viser, hvor ofte en rigtig fil er nummer 1, blandt de 3 første og blandt de 10 første.
MRR er gennemsnittet af 1 divideret med den rigtige fils plads, så 1,00 er bedst.

| Søgning | Spørgsmål | Nr. 1 | Top 3 | Top 10 | MRR |
|---|---:|---:|---:|---:|---:|
| Stifinder, udvikling | 80 | 90 % | 99 % | 99 % | 0,94 |
| Kun filnavne, uden fyldord, udvikling | 80 | 8 % | 8 % | 8 % | 0,08 |
| Kun filnavne, udvikling | 80 | 4 % | 4 % | 4 % | 0,04 |
| Stifinder, test | 40 | 85 % | 85 % | 93 % | 0,86 |
| Kun filnavne, uden fyldord, test | 40 | 5 % | 5 % | 5 % | 0,05 |
| Kun filnavne, test | 40 | 0 % | 0 % | 0 % | 0,00 |

Målt uden Claude på 500 opdigtede filer og mapper. Søgningen er rettet til efter de 80 spørgsmål i "udvikling". De 40 i "test" blev skrevet først, lagt til side og kørt, da søgningen var færdig.

"Kun filnavne" kræver, at alle ord i spørgsmålet står i filnavnet, og viser den nyeste først. "Uden fyldord" hjælper den ved at fjerne ord som "find" og "min". Søgefeltet i Windows kan også finde tekst i filer, så det er ikke en måling af Windows.

Filer, spørgsmål, ordliste og søgning er lavet af den samme (en AI), så testen er ikke blind, og tallene er sikkert højere, end de vil være på en rigtig computer. Ord, som nogle af testspørgsmålene hænger på, for eksempel "strøm" om en elregning, blev med vilje holdt ude af ordlisten. Det forklarer de fleste af fejlene i testen.

## Stifinder, udvikling

| Slags spørgsmål | Spørgsmål | Nr. 1 | Top 3 | Top 10 | MRR |
|---|---:|---:|---:|---:|---:|
| andre ord | 10 | 90 % | 100 % | 100 % | 0,95 |
| engelsk | 10 | 100 % | 100 % | 100 % | 1,00 |
| kun i teksten | 10 | 80 % | 100 % | 100 % | 0,88 |
| navn | 10 | 100 % | 100 % | 100 % | 1,00 |
| stavefejl | 10 | 100 % | 100 % | 100 % | 1,00 |
| tid | 10 | 90 % | 100 % | 100 % | 0,95 |
| type og sted | 10 | 100 % | 100 % | 100 % | 1,00 |
| vag | 10 | 60 % | 90 % | 90 % | 0,73 |

Spørgsmål, hvor den rigtige fil ikke var nummer 1:

| Nr. | Spørgsmål | Plads | Øverst stod |
|---|---|---|---|
| U15 | eksamensudskrift | 2 | Karakterer oversigt.xlsx |
| U23 | opsigelsen af mit job som tjener | 2 | Kontrakt tjener.pdf |
| U30 | svarene om deletaxa fra spørgeskemaet | 3 | Spørgeskema.docx |
| U40 | dokumenter jeg skrev efter 1. november | 2 | Todo.md |
| U72 | noget om hvad jeg tjener | 2 | Kontrakt tjener.pdf |
| U75 | hvad koster det at få lavet en hjemmeside hos mig | 2 | Tilbud hjemmeside Fjordby Cykler.pdf |
| U76 | hvor langt opsigelsesvarsel har jeg | 3 | Kontrakt_skabelon_freelance.docx |
| U79 | hvornår skal jeg på arbejde i december | ikke fundet | Vagtplan jul.xlsx |

## Stifinder, test

| Slags spørgsmål | Spørgsmål | Nr. 1 | Top 3 | Top 10 | MRR |
|---|---:|---:|---:|---:|---:|
| andre ord | 5 | 80 % | 80 % | 100 % | 0,82 |
| engelsk | 5 | 40 % | 40 % | 60 % | 0,47 |
| kun i teksten | 5 | 100 % | 100 % | 100 % | 1,00 |
| navn | 5 | 100 % | 100 % | 100 % | 1,00 |
| stavefejl | 5 | 100 % | 100 % | 100 % | 1,00 |
| tid | 5 | 100 % | 100 % | 100 % | 1,00 |
| type og sted | 5 | 80 % | 80 % | 80 % | 0,80 |
| vag | 5 | 80 % | 80 % | 100 % | 0,83 |

Spørgsmål, hvor den rigtige fil ikke var nummer 1:

| Nr. | Spørgsmål | Plads | Øverst stod |
|---|---|---|---|
| T10 | regningen for strøm | 10 | faktura_84412.pdf |
| T25 | python filer om sortering | ikke fundet | Aflevering 4 sortering.pdf |
| T32 | rental agreement | 12 | Internet aftale.pdf |
| T33 | bank statement october | 4 | attachment.pdf |
| T35 | non disclosure agreement | ikke fundet | Internet aftale.pdf |
| T39 | det jeg skulle lave til den nye kunde med yoga | 7 | Kundeliste.xlsx |
