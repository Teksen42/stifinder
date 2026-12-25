# Måling af søgningen

150 spørgsmål (de offentlige) fra 3 personer, stillet som om det er 25-12-2026 kl. 12.00.
Søgningen er målt uden Claude.

## Samlet

| Søgning | Spørgsmål | hit@1 | hit@3 | hit@10 | MRR | Næstbedst øverst |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| **Stifinder** | 135 | 75,6 % (68,1-83,0) | 84,4 % (77,8-90,4) | 87,4 % (81,5-92,6) | 80,2 % (73,9-86,1) | 2,2 % (0,0-5,2) |
| Kun filnavnet, alle ord | 135 | 8,1 % (3,7-13,3) | 8,1 % (3,7-13,3) | 8,1 % (3,7-13,3) | 8,1 % (3,7-13,3) | 0,0 % (0,0-0,0) |
| Kun filnavnet, uden småord | 135 | 10,4 % (5,9-15,6) | 10,4 % (5,9-15,6) | 10,4 % (5,9-15,6) | 10,4 % (5,9-15,6) | 0,0 % (0,0-0,0) |

Stifinder mod filnavnet uden småord: hit@1 +65,2 point (+57,0 til +72,6), hit@3 +74,1 point (+66,7 til +81,5), hit@10 +77,0 point (+69,6 til +83,7), MRR +69,8 point (+62,3 til +76,6).

Sådan er der regnet: hit@k er, hvor tit en rigtig fil er blandt de første k. MRR er gennemsnittet af 1 delt med den
rigtige fils plads, blandt de første 50. En næstbedst fil tæller aldrig som rigtig. Næstbedst øverst er, hvor tit
sådan en stod først. Spørgsmål uden svar er ikke med i tabellerne, men har deres eget afsnit.
I parentes står det område, det sande tal ligger i med 95 % sikkerhed (bootstrap over spørgsmål, 5.000 træk, frø 20261225).
Gik alle spørgsmål i en gruppe ens, er området tomt. Det betyder, at metoden ikke kan se usikkerheden, og ikke, at tallet er sikkert.
Filnavnet er som i Windows: alle ord skal stå i navnet, og den nyeste fil kommer først.

## Kategorier

| Kategori | Spørgsmål | hit@1 | hit@3 | hit@10 | MRR | Næstbedst øverst |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| engelsk | 9 | 88,9 % (66,7-100,0) | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 92,6 % (77,8-100,0) | 0,0 % (0,0-0,0) |
| indhold | 16 | 93,8 % (81,3-100,0) | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 96,9 % (90,6-100,0) | 0,0 % (0,0-0,0) |
| mappe | 9 | 55,6 % (22,2-88,9) | 66,7 % (33,3-100,0) | 66,7 % (33,3-100,0) | 59,8 % (27,4-88,9) | 0,0 % (0,0-0,0) |
| navn | 10 | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 0,0 % (0,0-0,0) |
| omskrivning | 14 | 7,1 % (0,0-21,4) | 28,6 % (7,1-50,0) | 35,7 % (14,3-57,3) | 18,2 % (5,6-34,2) | 7,1 % (0,0-21,4) |
| sammensat ord | 10 | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 0,0 % (0,0-0,0) |
| stavefejl | 13 | 84,6 % (61,5-100,0) | 92,3 % (76,9-100,0) | 92,3 % (76,9-100,0) | 88,9 % (71,2-100,0) | 7,7 % (0,0-23,1) |
| sted | 8 | 87,5 % (62,5-100,0) | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 91,7 % (75,0-100,0) | 0,0 % (0,0-0,0) |
| størrelse | 6 | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 0,0 % (0,0-0,0) |
| synonym | 12 | 41,7 % (16,7-66,7) | 58,3 % (33,3-83,3) | 83,3 % (58,3-100,0) | 54,4 % (31,9-77,1) | 8,3 % (0,0-25,0) |
| tid | 15 | 80,0 % (60,0-100,0) | 93,3 % (80,0-100,0) | 93,3 % (80,0-100,0) | 86,7 % (70,0-100,0) | 0,0 % (0,0-0,0) |
| type | 8 | 87,5 % (62,5-100,0) | 87,5 % (62,5-100,0) | 87,5 % (62,5-100,0) | 87,9 % (63,7-100,0) | 0,0 % (0,0-0,0) |
| version | 5 | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 100,0 % (100,0-100,0) | 0,0 % (0,0-0,0) |

## Sværhedsgrad

| Sværhedsgrad | Spørgsmål | hit@1 | hit@3 | hit@10 | MRR | Næstbedst øverst |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| let | 32 | 93,8 % (84,4-100,0) | 96,9 % (90,6-100,0) | 100,0 % (100,0-100,0) | 95,6 % (88,8-100,0) | 0,0 % (0,0-0,0) |
| middel | 74 | 73,0 % (62,2-82,4) | 83,8 % (74,3-91,9) | 87,8 % (79,7-94,6) | 78,6 % (69,9-86,4) | 2,7 % (0,0-6,8) |
| svær | 29 | 62,1 % (44,8-79,3) | 72,4 % (55,2-86,2) | 72,4 % (55,2-86,2) | 67,2 % (50,6-82,5) | 3,4 % (0,0-10,3) |

## Tid pr. spørgsmål

Median 2,1 ms, 95-percentil 15,2 ms, langsomste 107,1 ms.
Det er med 370 til 547 filer pr. person og siger ikke noget om en hel computer.

## Spørgsmål uden svar

**10 af 15 er klaret rigtigt.** Det er en fejl at vise en fil som et sikkert svar.

Et svar er sikkert, når søgningen ikke selv siger, at intet passer godt. Det er det, brugeren ser.

- Den anden vej er 17 af 102 rigtige svar øverst vist som usikre.
- 1 af 15 gav ingen hits.
- Topscoren er 0,578 i midten, mod 0,752 for spørgsmål med et svar.
- Et spørgsmål med svar scorer højere end et uden i 77,0 % af parrene. 50 % er et møntkast, og 100 % er helt adskilt.

## Fejl (38)

Spørgsmål, hvor den rigtige fil ikke stod øverst, eller hvor der blev svaret på noget, der ikke er noget svar på. De værste kommer først.
I 8 af alle spørgsmål stod en mappe øverst, og det tæller som en fejl.

| Id | Kategori | Sværhedsgrad | Spørgsmål | Rigtig fil | Plads | Øverst stod |
| --- | --- | --- | --- | --- | --- | --- |
| q097 | tid | svær | video fra 3. søndag i advent | VID-20261213-WA0003.mp4 | ikke i de første 50 | madplan uge 48.docx |
| q140 | omskrivning | middel | hvad får jeg at leve for når jeg bliver gammel | PK_oversigt.pdf | ikke i de første 50 | Slutseddel Skoda.pdf |
| q144 | omskrivning | svær | hvorfor jeg fortjener flere penge på arbejdet | lønforhandling noter.docx | ikke i de første 50 | invitation_final.pdf |
| q145 | omskrivning | middel | dengang de stjal vores maskiner | indbrud værksted.docx | ikke i de første 50 | høreprøve 2025.pdf |
| q147 | omskrivning | svær | hvem tager over hvis jeg falder om | efter mig.docx | ikke i de første 50 | APV 2025.docx |
| q148 | omskrivning | middel | knægten der faldt på arbejde | anmeldelse 14 sep.pdf | ikke i de første 50 | APV 2025.docx |
| q149 | omskrivning | svær | skal vi blive til et aps | revisor møde.docx | ikke i de første 50 | ingenting |
| q150 | omskrivning | svær | har vi penge nok til at komme igennem vinteren | likviditet forår 27.xlsx | ikke i de første 50 | mangler betaling.xlsx |
| q168 | mappe | middel | mappe med strikkeopskrifter | Strik | ikke i de første 50 | Opskrifter |
| q171 | mappe | middel | mappen på sagen hos boligforeningen | Møllehaven - vinduer | ikke i de første 50 | Skabeloner |
| q184 | intet svar | middel | årsopgørelse 2022 | ingen | skulle ikke svare | Årsopgørelse 2025.pdf |
| q196 | intet svar | svær | årsrapport 2026 | ingen | skulle ikke svare | Årsrapport 2025 underskrevet.pdf |
| q198 | intet svar | svær | faktura til damgaard | ingen | skulle ikke svare | Damgaard - udestue |
| q199 | intet svar | middel | alis lønsedler | ingen | skulle ikke svare | uge 51 Ali.xlsx |
| q200 | intet svar | svær | byggetilladelse til bruuns carport | ingen | skulle ikke svare | Bruun - carport |
| q108 | type | svær | apk til restefest | app-release.apk | nr. 32 | restefest |
| q170 | mappe | middel | hvor er alle referaterne fra bestyrelsen | Bestyrelse | nr. 22 | Referat 2026-12-02.docx |
| q015 | synonym | middel | lønforhøjelse kystlink | Tillæg til kontrakt 2026.pdf | nr. 21 | Kystlink |
| q032 | stavefejl | middel | forskudsopgørlse næste år | Forskud_2027.pdf | nr. 16 | Årsopgørelse 2025.pdf |
| q134 | omskrivning | svær | kan jeg få flere vagter efter nytår | Noter 1-1 med Rikke.docx | nr. 16 | vagtplan efterår 2026.xlsx |
| q141 | omskrivning | svær | det jeg skal sige til festen i maj | til Frida.docx | nr. 15 | Mette og Jens fest |
| q028 | synonym | middel | lærlingekontrakt | uddannelsesaftale.pdf | nr. 12 | anmeldelse 14 sep.pdf |
| q016 | synonym | middel | min opsigelse til storkøb | brev til Storkøb jan.docx | nr. 7 | Ansættelsesbevis.pdf |
| q026 | synonym | middel | hvem skylder kontingent | restance liste.xlsx | nr. 6 | kontingent fagforening.pdf |
| q029 | synonym | let | sygedage medarbejdere 2026 | fravær 2026.xlsx | nr. 4 | P-55021.pdf |
| q146 | omskrivning | middel | ham der var sur over sin terrasse | svar på klage.docx | nr. 4 | Kirkegaard - terrasse |
| q027 | synonym | middel | fyringen af jonny | brev 23-08.docx | nr. 3 | skriftlig advarsel.docx |
| q124 | sted | middel | synsrapport i biler hvor den blev godkendt | omsyn sprinter.pdf | nr. 3 | syn sprinter.pdf |
| q135 | omskrivning | svær | hvad gør vi når nogen i gruppen altid kommer for sent | samarbejde.docx | nr. 3 | kampagne.md |
| q137 | omskrivning | middel | mailen hvor de sagde nej til mig | SV_ Din ansøgning.eml | nr. 3 | mail varmemester.txt |
| q151 | engelsk | let | my resume in english | Resume_ET_eng.docx | nr. 3 | CV_Emil_Thorup_2026.docx |
| q164 | mappe | middel | hvor ligger koden til restefest | restefest | nr. 3 | LoginScreen.kt |
| q019 | synonym | middel | anbefaling fra min gamle chef | Lars Storkøb.pdf | nr. 2 | cv gammel.docx |
| q042 | stavefejl | middel | generalforsammling i håndbold | beretning og referat 2026.docx | nr. 2 | Generalforsamling |
| q080 | indhold | svær | hvad er mindstelønnen for en svend lige nu | overenskomst satser 2026.pdf | nr. 2 | opslag vi søger svend.docx |
| q089 | tid | middel | lønseddel marts sidste år | lonspec_2025_03.pdf | nr. 2 | Lønseddel jan 2025.pdf |
| q100 | tid | middel | timesedler fra sidste uge | uge 51 Ali.xlsx, uge 51 Kasper.xlsx, uge 51 Mikkel.xlsx | nr. 2 | Timesedler |
| q138 | omskrivning | svær | hvad beboerne synes om at give deres rester væk | udskrift_beboer4.docx | nr. 2 | Rapport_endelig.pdf |
