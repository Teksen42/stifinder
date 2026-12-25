# Sikkerhed

## Har du fundet en fejl i sikkerheden?

Skriv det privat og ikke i en almindelig sag: gå til fanen **Security** her på GitHub, og vælg **Report a vulnerability**.

Fortæl gerne, hvad der kan gå galt, hvordan man ser det, og hvilken version det er (Egenskaber på `Stifinder.exe`, fanen Detaljer).
**Send aldrig rigtige CPR-numre, nøgler eller dokumenter.** Lav et eksempel med opdigtede oplysninger.

Stifinder laves af én person i fritiden. Jeg svarer, så hurtigt jeg kan, og skriver, hvornår en rettelse kan være klar.

## Hvilke versioner bliver rettet

Kun den nyeste. En rettelse kommer som en ny version.

## Hvad programmet lover

Løfterne står i [docs/design.md](docs/design.md): intet slettes endeligt, intet flyttes uden et ja, CPR-numre i filernes tekst gemmes ikke i indekset (filnavne gemmes, som de er),
og filernes indhold bliver på computeren. Kan du få programmet til at bryde et af dem, er det en sikkerhedsfejl, også når det ikke ligner et angreb.

[docs/trusselsmodel.md](docs/trusselsmodel.md) siger, hvad der er gjort noget ved, og hvad programmet **ikke** beskytter mod.

## Er filen ægte?

Programmet er ikke kodesigneret. Hver udgivelse har i stedet en attest fra GitHub, der viser, at zip-filen er bygget ud fra koden her:

```powershell
gh attestation verify Stifinder-1.0.0-win-x64.zip --repo Teksen42/stifinder
```
