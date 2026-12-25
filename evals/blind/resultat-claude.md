# Måling med Claude

Kørt den 25. december 2026 med `claude-haiku-5-5` gennem det rigtige API. Filer og spørgsmål er de opdigtede i denne mappe.
"Med uddrag" er, når Claude også må se lidt af teksten i filerne. Det er slået fra, til brugeren selv slår det til.

## De låste spørgsmål

Stillet én gang med Claude, og intet er ændret bagefter. Tallene uden Claude er fra `resultat-laast.md`.

| Søgning | Spørgsmål | Nr. 1 | Top 3 | Uden svar, klaret rigtigt |
| --- | ---: | ---: | ---: | ---: |
| Uden Claude | 45 | 77,8 % (64,4-88,9) | 91,1 % (82,2-97,8) | 4 af 5 |
| **Med Claude** | 45 | **95,6 % (88,9-100,0)** | 97,8 % (93,3-100,0) | 4 af 5 |

Et af de 50 spørgsmål nåede grænsen på 12 sekunder og fik det lokale svar i stedet.

## De åbne spørgsmål

| Søgning | Spørgsmål | Nr. 1 | Top 3 | Uden svar, klaret rigtigt |
| --- | ---: | ---: | ---: | ---: |
| Uden Claude | 135 | 75,6 % (68,1-83,0) | 84,4 % (77,8-90,4) | 10 af 15 |
| Med Claude | 135 | 88,1 % (82,2-93,3) | 92,6 % (88,1-96,3) | 14 af 15 |
| Med Claude og uddrag af teksten | 135 | 92,6 % (88,1-97,0) | 93,3 % (88,9-97,0) | 13 af 15 |

I parentes står det område, det sande tal ligger i med 95 % sikkerhed (bootstrap over spørgsmål).

Den rigtige fil som nr. 1, fordelt på slags:

| Kategori | Uden Claude | Med Claude | Med uddrag |
| --- | ---: | ---: | ---: |
| engelsk | 8 af 9 | 9 af 9 | 9 af 9 |
| indhold | 15 af 16 | 12 af 16 | 16 af 16 |
| mappe | 5 af 9 | 5 af 9 | 4 af 9 |
| navn | 10 af 10 | 10 af 10 | 10 af 10 |
| omskrivning | 1 af 14 | 9 af 14 | 10 af 14 |
| sammensat ord | 10 af 10 | 10 af 10 | 10 af 10 |
| stavefejl | 11 af 13 | 13 af 13 | 13 af 13 |
| sted | 7 af 8 | 8 af 8 | 8 af 8 |
| størrelse | 6 af 6 | 6 af 6 | 6 af 6 |
| synonym | 5 af 12 | 12 af 12 | 12 af 12 |
| tid | 12 af 15 | 13 af 15 | 14 af 15 |
| type | 7 af 8 | 8 af 8 | 8 af 8 |
| version | 5 af 5 | 4 af 5 | 5 af 5 |

- Med Claude blev 24 spørgsmål rigtige, som ikke var det før, og 7 gik den anden vej. Med uddrag var det 24 og 1.
- Størst er forskellen, hvor spørgsmålet bruger andre ord end filen ("omskrivning" og "synonym").
- Uden uddrag bliver den dårligere, når svaret kun står i teksten. Det er nok, fordi Claude kun får
  navnene at se og ikke ved, at ordene er fundet inde i filen.
- Et svar tager omkring 4 sekunder. De lokale hits er klar på nogle få millisekunder.
- De 150 spørgsmål brugte 382.295 tokens ind og 73.297 ud uden uddrag, og 659.947 ind og 72.600 ud med. Efter prislisten den dag er det under 1 krone pr. omgang.

## Husk

Claude har også skrevet filerne og spørgsmålene, så den har nok lettere ved dem end ved rigtige menneskers. Regn med lavere tal på en rigtig
computer. De åbne spørgsmål er målt i seks dele, som er lagt sammen bagefter.
