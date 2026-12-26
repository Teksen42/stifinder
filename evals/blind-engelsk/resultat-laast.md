# Måling af søgningen

60 spørgsmål (de låste) fra 2 personer, stillet som om det er 25-12-2026 kl. 12.00.
Søgningen er målt uden Claude.

## Samlet

| Søgning | Spørgsmål | hit@1 | hit@3 | hit@10 | MRR | Næstbedst øverst |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| **Stifinder** | 51 | 70,6 % (58,8-82,4) | 72,5 % (60,8-84,3) | 78,4 % (66,7-88,2) | 73,2 % (61,7-84,2) | 0,0 % (0,0-0,0) |
| Kun filnavnet, alle ord | 51 | 7,8 % (2,0-15,7) | 7,8 % (2,0-15,7) | 7,8 % (2,0-15,7) | 7,8 % (2,0-15,7) | 0,0 % (0,0-0,0) |
| Kun filnavnet, uden småord | 51 | 7,8 % (2,0-15,7) | 7,8 % (2,0-15,7) | 7,8 % (2,0-15,7) | 7,8 % (2,0-15,7) | 0,0 % (0,0-0,0) |

Stifinder mod filnavnet uden småord: hit@1 +62,7 point (+49,0 til +76,5), hit@3 +64,7 point (+51,0 til +76,5), hit@10 +70,6 point (+56,9 til +82,4), MRR +65,4 point (+52,6 til +77,5).

Sådan er der regnet: hit@k er, hvor tit en rigtig fil er blandt de første k. MRR er gennemsnittet af 1 delt med den
rigtige fils plads, blandt de første 50. En næstbedst fil tæller aldrig som rigtig. Næstbedst øverst er, hvor tit
sådan en stod først. Spørgsmål uden svar er ikke med i tabellerne, men har deres eget afsnit.
I parentes står det område, det sande tal ligger i med 95 % sikkerhed (bootstrap over spørgsmål, 5.000 træk, frø 20261225).
Gik alle spørgsmål i en gruppe ens, er området tomt. Det betyder, at metoden ikke kan se usikkerheden, og ikke, at tallet er sikkert.
Filnavnet er som i Windows: alle ord skal stå i navnet, og den nyeste fil kommer først.

## Kategorier

| Kategori | Spørgsmål | hit@1 | hit@3 | hit@10 | MRR | Næstbedst øverst |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| dansk fil | 8 | 62,5 % (25,0-87,8) | 62,5 % (25,0-87,8) | 75,0 % (37,5-100,0) | 66,5 % (33,8-90,9) | 0,0 % (0,0-0,0) |
| indhold | 8 | 75,0 % (37,5-100,0) | 87,5 % (62,5-100,0) | 100,0 % (100,0-100,0) | 82,6 % (59,0-100,0) | 0,0 % (0,0-0,0) |
| mappe | 2 | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 0,0 % (0,0-0,0) |
| navn | 4 | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 0,0 % (0,0-0,0) |
| omskrivning | 5 | 40,0 % (0,0-80,0) | 40,0 % (0,0-80,0) | 40,0 % (0,0-80,0) | 41,4 % (1,4-81,4) | 0,0 % (0,0-0,0) |
| stavefejl | 4 | 75,0 % (25,0-100,0) | 75,0 % (25,0-100,0) | 75,0 % (25,0-100,0) | 76,6 % (29,7-100,0) | 0,0 % (0,0-0,0) |
| sted | 2 | 50,0 % (0,0-100,0) | 50,0 % (0,0-100,0) | 50,0 % (0,0-100,0) | 50,0 % (0,0-100,0) | 0,0 % (0,0-0,0) |
| størrelse | 2 | 50,0 % (0,0-100,0) | 50,0 % (0,0-100,0) | 50,0 % (0,0-100,0) | 50,0 % (0,0-100,0) | 0,0 % (0,0-0,0) |
| synonym | 5 | 40,0 % (0,0-80,0) | 40,0 % (0,0-80,0) | 60,0 % (20,0-100,0) | 44,0 % (5,1-82,9) | 0,0 % (0,0-0,0) |
| tid | 6 | 83,3 % (50,0-100,0) | 83,3 % (50,0-100,0) | 83,3 % (50,0-100,0) | 84,7 % (54,2-100,0) | 0,0 % (0,0-0,0) |
| type | 3 | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 0,0 % (0,0-0,0) |
| version | 2 | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 0,0 % (0,0-0,0) |

## Sværhedsgrad

| Sværhedsgrad | Spørgsmål | hit@1 | hit@3 | hit@10 | MRR | Næstbedst øverst |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| let | 15 | 93,3 % (80,0-100,0) | 93,3 % (80,0-100,0) | 93,3 % (80,0-100,0) | 93,3 % (80,0-100,0) | 0,0 % (0,0-0,0) |
| middel | 29 | 62,1 % (44,8-79,3) | 62,1 % (44,8-79,3) | 72,4 % (55,2-86,2) | 64,7 % (47,6-80,7) | 0,0 % (0,0-0,0) |
| svær | 7 | 57,1 % (28,6-85,7) | 71,4 % (42,9-100,0) | 71,4 % (42,9-100,0) | 65,3 % (31,6-92,9) | 0,0 % (0,0-0,0) |

## Tid pr. spørgsmål

Median 3,0 ms, 95-percentil 43,7 ms, langsomste 142,3 ms.
Det er med 339 til 360 filer pr. person og siger ikke noget om en hel computer.

## Spørgsmål uden svar

**7 af 9 er klaret rigtigt.** Det er en fejl at vise en fil som et sikkert svar.

Et svar er sikkert, når søgningen ikke selv siger, at intet passer godt. Det er det, brugeren ser.

- Den anden vej er 7 af 36 rigtige svar øverst vist som usikre.
- 0 af 9 gav ingen hits.
- Topscoren er 0,631 i midten, mod 0,685 for spørgsmål med et svar.
- Et spørgsmål med svar scorer højere end et uden i 61,9 % af parrene. 50 % er et møntkast, og 100 % er helt adskilt.

## Fejl (17)

Spørgsmål, hvor den rigtige fil ikke stod øverst, eller hvor der blev svaret på noget, der ikke er noget svar på. De værste kommer først.
I 1 af alle spørgsmål stod en mappe øverst, og det tæller som en fejl.

De låste spørgsmål bliver ikke vist, så de kan bruges igen.

| Id | Kategori | Sværhedsgrad | Plads |
| --- | --- | --- | --- |
| q013 | synonym | svær | ikke i de første 50 |
| q059 | sted | middel | ikke i de første 50 |
| q066 | størrelse | let | ikke i de første 50 |
| q072 | omskrivning | middel | ikke i de første 50 |
| q077 | omskrivning | middel | ikke i de første 50 |
| q088 | dansk fil | middel | ikke i de første 50 |
| q103 | intet svar | middel | skulle ikke svare |
| q111 | intet svar | svær | skulle ikke svare |
| q010 | synonym | middel | nr. 18 |
| q023 | stavefejl | middel | nr. 16 |
| q093 | dansk fil | middel | nr. 15 |
| q075 | omskrivning | svær | nr. 14 |
| q049 | tid | middel | nr. 12 |
| q038 | indhold | middel | nr. 9 |
| q011 | synonym | middel | nr. 7 |
| q080 | dansk fil | middel | nr. 4 |
| q034 | indhold | svær | nr. 2 |
