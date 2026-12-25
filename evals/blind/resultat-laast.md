# Måling af søgningen

50 spørgsmål (de låste) fra 3 personer, stillet som om det er 25-12-2026 kl. 12.00.
Søgningen er målt uden Claude.

## Samlet

| Søgning | Spørgsmål | hit@1 | hit@3 | hit@10 | MRR | Næstbedst øverst |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| **Stifinder** | 45 | 77,8 % (64,4-88,9) | 91,1 % (82,2-97,8) | 91,1 % (82,2-97,8) | 84,1 % (74,1-92,2) | 0,0 % (0,0-0,0) |
| Kun filnavnet, alle ord | 45 | 2,2 % (0,0-6,7) | 2,2 % (0,0-6,7) | 2,2 % (0,0-6,7) | 2,2 % (0,0-6,7) | 0,0 % (0,0-0,0) |
| Kun filnavnet, uden småord | 45 | 2,2 % (0,0-6,7) | 2,2 % (0,0-6,7) | 2,2 % (0,0-6,7) | 2,2 % (0,0-6,7) | 0,0 % (0,0-0,0) |

Stifinder mod filnavnet uden småord: hit@1 +75,6 point (+62,2 til +86,7), hit@3 +88,9 point (+77,8 til +97,8), hit@10 +88,9 point (+77,8 til +97,8), MRR +81,9 point (+71,9 til +91,1).

Sådan er der regnet: hit@k er, hvor tit en rigtig fil er blandt de første k. MRR er gennemsnittet af 1 delt med den
rigtige fils plads, blandt de første 50. En næstbedst fil tæller aldrig som rigtig. Næstbedst øverst er, hvor tit
sådan en stod først. Spørgsmål uden svar er ikke med i tabellerne, men har deres eget afsnit.
I parentes står det område, det sande tal ligger i med 95 % sikkerhed (bootstrap over spørgsmål, 5.000 træk, frø 20261225).
Gik alle spørgsmål i en gruppe ens, er området tomt. Det betyder, at metoden ikke kan se usikkerheden, og ikke, at tallet er sikkert.
Filnavnet er som i Windows: alle ord skal stå i navnet, og den nyeste fil kommer først.

## Kategorier

| Kategori | Spørgsmål | hit@1 | hit@3 | hit@10 | MRR | Næstbedst øverst |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| engelsk | 3 | 66,7 % (0,0-100,0) | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 83,3 % (50,0-100,0) | 0,0 % (0,0-0,0) |
| indhold | 6 | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 0,0 % (0,0-0,0) |
| mappe | 3 | 66,7 % (0,0-100,0) | 66,7 % (0,0-100,0) | 66,7 % (0,0-100,0) | 66,7 % (0,0-100,0) | 0,0 % (0,0-0,0) |
| navn | 4 | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 0,0 % (0,0-0,0) |
| omskrivning | 4 | 25,0 % (0,0-75,0) | 50,0 % (0,0-100,0) | 50,0 % (0,0-100,0) | 37,5 % (0,0-75,0) | 0,0 % (0,0-0,0) |
| sammensat ord | 4 | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 0,0 % (0,0-0,0) |
| stavefejl | 5 | 80,0 % (40,0-100,0) | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 86,7 % (60,0-100,0) | 0,0 % (0,0-0,0) |
| sted | 2 | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 0,0 % (0,0-0,0) |
| størrelse | 2 | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 0,0 % (0,0-0,0) |
| synonym | 4 | 25,0 % (0,0-75,0) | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 62,5 % (50,0-87,5) | 0,0 % (0,0-0,0) |
| tid | 5 | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 0,0 % (0,0-0,0) |
| type | 2 | 50,0 % (0,0-100,0) | 50,0 % (0,0-100,0) | 50,0 % (0,0-100,0) | 50,0 % (0,0-100,0) | 0,0 % (0,0-0,0) |
| version | 1 | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 0,0 % (0,0-0,0) |

## Sværhedsgrad

| Sværhedsgrad | Spørgsmål | hit@1 | hit@3 | hit@10 | MRR | Næstbedst øverst |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| let | 10 | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 0,0 % (0,0-0,0) |
| middel | 27 | 81,5 % (66,7-96,3) | 96,3 % (88,9-100,0) | 96,3 % (88,9-100,0) | 88,3 % (77,8-96,3) | 0,0 % (0,0-0,0) |
| svær | 8 | 37,5 % (12,5-75,0) | 62,5 % (25,0-87,5) | 62,5 % (25,0-87,5) | 50,0 % (18,8-81,3) | 0,0 % (0,0-0,0) |

## Tid pr. spørgsmål

Median 2,1 ms, 95-percentil 51,2 ms, langsomste 113,8 ms.
Det er med 370 til 547 filer pr. person og siger ikke noget om en hel computer.

## Spørgsmål uden svar

**4 af 5 er klaret rigtigt.** Det er en fejl at vise en fil som et sikkert svar.

Et svar er sikkert, når søgningen ikke selv siger, at intet passer godt. Det er det, brugeren ser.

- Den anden vej er 2 af 35 rigtige svar øverst vist som usikre.
- 1 af 5 gav ingen hits.
- Topscoren er 0,070 i midten, mod 0,787 for spørgsmål med et svar.
- Et spørgsmål med svar scorer højere end et uden i 92,0 % af parrene. 50 % er et møntkast, og 100 % er helt adskilt.

## Fejl (11)

Spørgsmål, hvor den rigtige fil ikke stod øverst, eller hvor der blev svaret på noget, der ikke er noget svar på. De værste kommer først.
I 1 af alle spørgsmål stod en mappe øverst, og det tæller som en fejl.

De låste spørgsmål bliver ikke vist, så de kan bruges igen.

| Id | Kategori | Sværhedsgrad | Plads |
| --- | --- | --- | --- |
| q113 | type | svær | ikke i de første 50 |
| q133 | omskrivning | svær | ikke i de første 50 |
| q139 | omskrivning | middel | ikke i de første 50 |
| q166 | mappe | svær | ikke i de første 50 |
| q183 | intet svar | svær | skulle ikke svare |
| q038 | stavefejl | middel | nr. 3 |
| q018 | synonym | svær | nr. 2 |
| q023 | synonym | middel | nr. 2 |
| q024 | synonym | middel | nr. 2 |
| q142 | omskrivning | middel | nr. 2 |
| q160 | engelsk | svær | nr. 2 |
