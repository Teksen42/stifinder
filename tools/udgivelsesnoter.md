## Nyt i {version}

(Skriv her med to til fem linjer, hvad brugeren får ud af versionen, og slet så denne linje.)

### Ændringer

{ændringer}

## Sådan kommer du i gang

1. Installér [.NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/10.0), hvis du ikke har den.
2. Hent `{fil}.zip`, og pak den ud i en mappe, kun du kan skrive i, for eksempel `%LOCALAPPDATA%\Programs\Stifinder`.
3. Start `Stifinder.exe`.

**Windows advarer første gang.** Programmet er ikke kodesigneret, så Windows kender ikke udgiveren og viser "Windows beskyttede din pc".
Tjek filen som beskrevet nedenfor. Vælg derefter "Flere oplysninger" og "Kør alligevel". Er Smart App Control slået til i Windows 11,
kan programmet blive blokeret helt.

## Tjek, at filen er ægte

Filen er bygget af GitHub ud fra koden i dette arkiv. Med [GitHub CLI](https://cli.github.com) kan du få det bekræftet:

```powershell
gh attestation verify {fil}.zip --repo {arkiv}
```

Uden GitHub CLI kan du sammenligne med linjen i `SHA256SUMS.txt`. Det viser, at filen er hentet rigtigt, men ikke hvem der har bygget den:

```powershell
(Get-FileHash {fil}.zip).Hash
```

`{fil}.sbom.json` er en liste over alle pakker i programmet i formatet CycloneDX.
