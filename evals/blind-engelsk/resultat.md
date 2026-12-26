# Måling af søgningen

60 spørgsmål (de offentlige) fra 2 personer, stillet som om det er 25-12-2026 kl. 12.00.
Søgningen er målt uden Claude.

## Samlet

| Søgning | Spørgsmål | hit@1 | hit@3 | hit@10 | MRR | Næstbedst øverst |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| **Stifinder** | 51 | 82,4 % (70,6-92,2) | 88,2 % (78,4-96,1) | 92,2 % (84,3-98,0) | 85,4 % (75,8-93,8) | 0,0 % (0,0-0,0) |
| Kun filnavnet, alle ord | 51 | 3,9 % (0,0-9,8) | 3,9 % (0,0-9,8) | 3,9 % (0,0-9,8) | 3,9 % (0,0-9,8) | 0,0 % (0,0-0,0) |
| Kun filnavnet, uden småord | 51 | 3,9 % (0,0-9,8) | 3,9 % (0,0-9,8) | 3,9 % (0,0-9,8) | 3,9 % (0,0-9,8) | 0,0 % (0,0-0,0) |

Stifinder mod filnavnet uden småord: hit@1 +78,4 point (+66,7 til +88,2), hit@3 +84,3 point (+74,5 til +94,1), hit@10 +88,2 point (+78,4 til +96,1), MRR +81,4 point (+71,1 til +90,9).

Sådan er der regnet: hit@k er, hvor tit en rigtig fil er blandt de første k. MRR er gennemsnittet af 1 delt med den
rigtige fils plads, blandt de første 50. En næstbedst fil tæller aldrig som rigtig. Næstbedst øverst er, hvor tit
sådan en stod først. Spørgsmål uden svar er ikke med i tabellerne, men har deres eget afsnit.
I parentes står det område, det sande tal ligger i med 95 % sikkerhed (bootstrap over spørgsmål, 5.000 træk, frø 20261225).
Gik alle spørgsmål i en gruppe ens, er området tomt. Det betyder, at metoden ikke kan se usikkerheden, og ikke, at tallet er sikkert.
Filnavnet er som i Windows: alle ord skal stå i navnet, og den nyeste fil kommer først.

## Kategorier

| Kategori | Spørgsmål | hit@1 | hit@3 | hit@10 | MRR | Næstbedst øverst |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| dansk fil | 8 | 87,5 % (62,5-100,0) | 87,5 % (62,5-100,0) | 87,5 % (62,5-100,0) | 87,5 % (62,5-100,0) | 0,0 % (0,0-0,0) |
| indhold | 7 | 85,7 % (57,1-100,0) | 85,7 % (57,1-100,0) | 100,0 % (100,0-100,0) | 87,8 % (63,3-100,0) | 0,0 % (0,0-0,0) |
| mappe | 3 | 33,3 % (0,0-100,0) | 66,7 % (0,0-100,0) | 100,0 % (100,0-100,0) | 56,7 % (20,0-100,0) | 0,0 % (0,0-0,0) |
| navn | 4 | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 0,0 % (0,0-0,0) |
| omskrivning | 5 | 80,0 % (40,0-100,0) | 80,0 % (40,0-100,0) | 80,0 % (40,0-100,0) | 80,0 % (40,0-100,0) | 0,0 % (0,0-0,0) |
| stavefejl | 4 | 75,0 % (25,0-100,0) | 75,0 % (25,0-100,0) | 75,0 % (25,0-100,0) | 75,0 % (25,0-100,0) | 0,0 % (0,0-0,0) |
| sted | 3 | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 0,0 % (0,0-0,0) |
| størrelse | 2 | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 0,0 % (0,0-0,0) |
| synonym | 5 | 60,0 % (20,0-100,0) | 80,0 % (40,0-100,0) | 80,0 % (40,0-100,0) | 67,2 % (28,4-100,0) | 0,0 % (0,0-0,0) |
| tid | 6 | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 0,0 % (0,0-0,0) |
| type | 2 | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 0,0 % (0,0-0,0) |
| version | 2 | 50,0 % (0,0-100,0) | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 66,7 % (33,3-100,0) | 0,0 % (0,0-0,0) |

## Sværhedsgrad

| Sværhedsgrad | Spørgsmål | hit@1 | hit@3 | hit@10 | MRR | Næstbedst øverst |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| let | 12 | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 0,0 % (0,0-0,0) |
| middel | 31 | 77,4 % (61,3-90,3) | 87,1 % (74,2-96,8) | 93,5 % (83,9-100,0) | 82,4 % (69,9-93,7) | 0,0 % (0,0-0,0) |
| svær | 8 | 75,0 % (37,5-100,0) | 75,0 % (37,5-100,0) | 75,0 % (37,5-100,0) | 75,0 % (37,5-100,0) | 0,0 % (0,0-0,0) |

## Tid pr. spørgsmål

Median 2,8 ms, 95-percentil 64,4 ms, langsomste 130,5 ms.
Det er med 339 til 360 filer pr. person og siger ikke noget om en hel computer.

## Spørgsmål uden svar

**8 af 9 er klaret rigtigt.** Det er en fejl at vise en fil som et sikkert svar.

Et svar er sikkert, når søgningen ikke selv siger, at intet passer godt. Det er det, brugeren ser.

- Den anden vej er 13 af 42 rigtige svar øverst vist som usikre.
- 1 af 9 gav ingen hits.
- Topscoren er 0,070 i midten, mod 0,677 for spørgsmål med et svar.
- Et spørgsmål med svar scorer højere end et uden i 86,3 % af parrene. 50 % er et møntkast, og 100 % er helt adskilt.

## Fejl (10)

Spørgsmål, hvor den rigtige fil ikke stod øverst, eller hvor der blev svaret på noget, der ikke er noget svar på. De værste kommer først.
I 1 af alle spørgsmål stod en mappe øverst, og det tæller som en fejl.

| Id | Kategori | Sværhedsgrad | Spørgsmål | Rigtig fil | Plads | Øverst stod |
| --- | --- | --- | --- | --- | --- | --- |
| q019 | stavefejl | svær | can you find the itinery for portugal with my parrents | Lisbon with Mom and Dad.docx | ikke i de første 50 | Wilma turns 3.xlsx |
| q068 | omskrivning | svær | that thing I wrote when my boss wanted to know why we were running so far behind | Rig 3 memo to Henrik.docx | ikke i de første 50 | Lukkedage 2026.pdf |
| q082 | dansk fil | middel | am I allowed to drill into the wall on a Sunday or will the neighbors hate me | Husorden Skovsneglen.pdf | ikke i de første 50 | Lisbon with Mom and Dad.docx |
| q104 | intet svar | let | What did the eye doctor say about my new glasses? | ingen | skulle ikke svare | Lab safety briefing.pptx |
| q018 | synonym | middel | mobile phone contract | order summary 5531.pdf | nr. 35 | Tannery contract countersigned.pdf |
| q035 | indhold | middel | which hymn was it Mum wanted, and the one she couldn't stand | what mum said on sunday.docx | nr. 7 | 03 Unst boat song alto.mp3 |
| q096 | mappe | middel | where have I been putting everything for Beth's wedding | B wedding | nr. 5 | guest list.xlsx |
| q016 | synonym | middel | telly instructions | UserGuide_43Q6_EN.pdf | nr. 3 | New Text Document.txt |
| q101 | version | middel | I want the allotment rules as they were passed, not one of Ken's drafts | Rules for plot holders - adopted March 2026.pdf | nr. 3 | rules draft 2.docx |
| q097 | mappe | middel | folder of caravan photos | caravan trips | nr. 2 | caravan |
