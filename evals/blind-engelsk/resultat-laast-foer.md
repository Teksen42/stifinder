# Måling af søgningen

60 spørgsmål (de låste) fra 2 personer, stillet som om det er 25-12-2026 kl. 12.00.
Søgningen er målt uden Claude.

## Samlet

| Søgning | Spørgsmål | hit@1 | hit@3 | hit@10 | MRR | Næstbedst øverst |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| **Stifinder** | 51 | 58,8 % (45,1-72,5) | 66,7 % (52,9-78,4) | 72,5 % (60,8-84,3) | 63,6 % (51,6-75,3) | 0,0 % (0,0-0,0) |
| Kun filnavnet, alle ord | 51 | 7,8 % (2,0-15,7) | 7,8 % (2,0-15,7) | 7,8 % (2,0-15,7) | 7,8 % (2,0-15,7) | 0,0 % (0,0-0,0) |
| Kun filnavnet, uden småord | 51 | 7,8 % (2,0-15,7) | 7,8 % (2,0-15,7) | 7,8 % (2,0-15,7) | 7,8 % (2,0-15,7) | 0,0 % (0,0-0,0) |

Stifinder mod filnavnet uden småord: hit@1 +51,0 point (+37,3 til +64,7), hit@3 +58,8 point (+45,1 til +72,5), hit@10 +64,7 point (+51,0 til +78,4), MRR +55,8 point (+43,1 til +68,4).

Sådan er der regnet: hit@k er, hvor tit en rigtig fil er blandt de første k. MRR er gennemsnittet af 1 delt med den
rigtige fils plads, blandt de første 50. En næstbedst fil tæller aldrig som rigtig. Næstbedst øverst er, hvor tit
sådan en stod først. Spørgsmål uden svar er ikke med i tabellerne, men har deres eget afsnit.
I parentes står det område, det sande tal ligger i med 95 % sikkerhed (bootstrap over spørgsmål, 5.000 træk, frø 20261225).
Gik alle spørgsmål i en gruppe ens, er området tomt. Det betyder, at metoden ikke kan se usikkerheden, og ikke, at tallet er sikkert.
Filnavnet er som i Windows: alle ord skal stå i navnet, og den nyeste fil kommer først.

## Kategorier

| Kategori | Spørgsmål | hit@1 | hit@3 | hit@10 | MRR | Næstbedst øverst |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| dansk fil | 8 | 12,5 % (0,0-37,5) | 25,0 % (0,0-50,0) | 25,0 % (0,0-50,0) | 19,1 % (2,6-43,2) | 0,0 % (0,0-0,0) |
| indhold | 8 | 75,0 % (37,5-100,0) | 87,5 % (62,5-100,0) | 87,5 % (62,5-100,0) | 82,4 % (58,5-100,0) | 0,0 % (0,0-0,0) |
| mappe | 2 | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 0,0 % (0,0-0,0) |
| navn | 4 | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 0,0 % (0,0-0,0) |
| omskrivning | 5 | 40,0 % (0,0-80,0) | 40,0 % (0,0-80,0) | 80,0 % (40,0-100,0) | 47,5 % (10,0-85,0) | 0,0 % (0,0-0,0) |
| stavefejl | 4 | 75,0 % (25,0-100,0) | 75,0 % (25,0-100,0) | 75,0 % (25,0-100,0) | 76,6 % (29,7-100,0) | 0,0 % (0,0-0,0) |
| sted | 2 | 0,0 % (0,0-0,0) | 0,0 % (0,0-0,0) | 0,0 % (0,0-0,0) | 1,6 % (0,0-3,2) | 0,0 % (0,0-0,0) |
| størrelse | 2 | 50,0 % (0,0-100,0) | 50,0 % (0,0-100,0) | 50,0 % (0,0-100,0) | 52,9 % (5,9-100,0) | 0,0 % (0,0-0,0) |
| synonym | 5 | 40,0 % (0,0-80,0) | 40,0 % (0,0-80,0) | 60,0 % (20,0-100,0) | 42,9 % (2,9-82,9) | 0,0 % (0,0-0,0) |
| tid | 6 | 83,3 % (50,0-100,0) | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 88,9 % (66,7-100,0) | 0,0 % (0,0-0,0) |
| type | 3 | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 0,0 % (0,0-0,0) |
| version | 2 | 50,0 % (0,0-100,0) | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 66,7 % (33,3-100,0) | 0,0 % (0,0-0,0) |

## Sværhedsgrad

| Sværhedsgrad | Spørgsmål | hit@1 | hit@3 | hit@10 | MRR | Næstbedst øverst |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| let | 15 | 86,7 % (66,7-100,0) | 86,7 % (66,7-100,0) | 86,7 % (66,7-100,0) | 87,1 % (67,8-100,0) | 0,0 % (0,0-0,0) |
| middel | 29 | 44,8 % (27,6-62,1) | 58,6 % (41,4-75,9) | 65,5 % (48,3-82,8) | 52,3 % (35,7-68,9) | 0,0 % (0,0-0,0) |
| svær | 7 | 57,1 % (14,3-85,7) | 57,1 % (14,3-85,7) | 71,4 % (42,9-100,0) | 60,2 % (22,2-87,5) | 0,0 % (0,0-0,0) |

## Tid pr. spørgsmål

Median 3,6 ms, 95-percentil 37,7 ms, langsomste 130,8 ms.
Det er med 339 til 360 filer pr. person og siger ikke noget om en hel computer.

## Spørgsmål uden svar

**7 af 9 er klaret rigtigt.** Det er en fejl at vise en fil som et sikkert svar.

Et svar er sikkert, når søgningen ikke selv siger, at intet passer godt. Det er det, brugeren ser.

- Den anden vej er 12 af 30 rigtige svar øverst vist som usikre.
- 1 af 9 gav ingen hits.
- Topscoren er 0,060 i midten, mod 0,598 for spørgsmål med et svar.
- Et spørgsmål med svar scorer højere end et uden i 57,7 % af parrene. 50 % er et møntkast, og 100 % er helt adskilt.

## Fejl (23)

Spørgsmål, hvor den rigtige fil ikke stod øverst, eller hvor der blev svaret på noget, der ikke er noget svar på. De værste kommer først.
I 2 af alle spørgsmål stod en mappe øverst, og det tæller som en fejl.

De låste spørgsmål bliver ikke vist, så de kan bruges igen.

| Id | Kategori | Sværhedsgrad | Plads |
| --- | --- | --- | --- |
| q010 | synonym | middel | ikke i de første 50 |
| q014 | synonym | let | ikke i de første 50 |
| q059 | sted | middel | ikke i de første 50 |
| q072 | omskrivning | middel | ikke i de første 50 |
| q083 | dansk fil | svær | ikke i de første 50 |
| q088 | dansk fil | middel | ikke i de første 50 |
| q103 | intet svar | middel | skulle ikke svare |
| q111 | intet svar | svær | skulle ikke svare |
| q080 | dansk fil | middel | nr. 33 |
| q062 | sted | middel | nr. 31 |
| q084 | dansk fil | middel | nr. 28 |
| q066 | størrelse | let | nr. 17 |
| q078 | dansk fil | middel | nr. 17 |
| q023 | stavefejl | middel | nr. 16 |
| q093 | dansk fil | middel | nr. 15 |
| q034 | indhold | svær | nr. 11 |
| q075 | omskrivning | svær | nr. 8 |
| q011 | synonym | middel | nr. 7 |
| q077 | omskrivning | middel | nr. 4 |
| q049 | tid | middel | nr. 3 |
| q079 | dansk fil | middel | nr. 3 |
| q099 | version | middel | nr. 3 |
| q033 | indhold | middel | nr. 2 |
