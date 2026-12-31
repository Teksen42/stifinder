# Sådan udgiver du en version

Du sætter et mærke (et tag) på koden og skubber det. GitHub kører testene, pakker programmet og laver en **kladde**. Intet kan
hentes af andre, før du selv trykker på "Publish release".

## Hver gang

1. **Vælg nummeret.** `1.2.3` betyder: 1 = noget er lavet om, så folk skal vænne sig til det. 2 = noget nyt. 3 = kun rettelser.
   Vil du have nogen til at prøve først, så skriv for eksempel `1.2.0-beta.1`. Den bliver mærket som en forhåndsversion.

2. **Prøv på din egen maskine.** Det tager et par minutter og er hurtigere end at vente på GitHub:

   ```powershell
   powershell -ExecutionPolicy Bypass -File tools\tjek.ps1
   powershell -ExecutionPolicy Bypass -File tools\pak.ps1 -Version 1.2.0
   ```

   Det sidste skript skriver, hvor filerne ligger. Pak zip-filen ud, start `Stifinder.exe`, og prøv en søgning og en oprydning.

3. **Sæt mærket på main, og skub det:**

   ```powershell
   git switch main
   git pull
   git tag -a v1.2.0 -m "Stifinder 1.2.0"
   git push origin v1.2.0
   ```

4. **Vent på "Udgiv"** under fanen Actions. Bliver den rød, så klik på jobbet. Fejlen står nederst.

5. **Læs kladden** under Releases. Skriv øverst med to til fem linjer, hvad brugeren får ud af versionen, og slet linjen i parentes.
   Listen over ændringer er lavet af dine commits. Slet de linjer, som brugeren ikke har glæde af.

6. **Hent zip-filen fra kladden, og prøv den en gang til.** Det er den fil, andre får, og den er ikke bygget på din maskine.

7. **Tryk på "Publish release".**

### Gik noget galt?

Er kladden ikke udgivet, så slet den på GitHub, slet mærket, ret fejlen, og begynd forfra med samme nummer:

```powershell
git push origin --delete v1.2.0
git tag -d v1.2.0
```

Er den udgivet, så lad den stå, og lav `1.2.1`. Nogen kan have hentet den, og to forskellige filer med samme nummer kan ingen finde ud af.

## Hvad der ligger i en udgivelse

| Fil | Hvad den er til |
|---|---|
| `Stifinder-1.2.0-win-x64.zip` | Programmet og kommandolinjen. Kræver .NET 10 Desktop Runtime. |
| `Stifinder-1.2.0-win-x64.sbom.json` | Styklisten: alle pakker i programmet med version og licens. Bliver der fundet et hul i en pakke, kan man se, hvilke versioner der er ramt. |
| `SHA256SUMS.txt` | Et fingeraftryk af de to filer. Viser, at de er hentet rigtigt. |

Attesten ligger ikke som en fil, men på GitHub. Den siger: "Denne zip er bygget af arbejdsgangen udgiv.yml ud fra dette commit", og GitHub
har skrevet under. Sådan tjekker man den:

```powershell
gh attestation verify Stifinder-1.2.0-win-x64.zip --repo Teksen42/stifinder
```

Styklisten er i formatet **CycloneDX** og ikke SPDX. CycloneDX er lavet af OWASP til at finde sårbare pakker, og det er det, vi skal bruge
den til. SPDX er først og fremmest lavet til licenser.

## Programmet er ikke kodesigneret

Det betyder tre ting for den, der henter det:

- Windows skriver "Windows beskyttede din pc" og "Ukendt udgiver". Man skal vælge "Flere oplysninger" og "Kør alligevel".
- Er Smart App Control slået til i Windows 11, kan programmet blive blokeret helt.
- På en arbejdscomputer kan firmaet have lukket for det.

Uden signatur begynder hver ny version forfra med at få et godt ry hos Windows. Attesten hjælper ikke på advarslen, for Windows kigger ikke efter den.

Hvad det ville kræve (Microsofts egne tal, læst 25. december 2026):

| Mulighed | Pris | For dig |
|---|---|---|
| Microsoft Store (som MSIX) | Gratis | Ingen advarsler. Programmet skal pakkes på en anden måde, og højreklikmenuen skal laves om. |
| SignPath Foundation | Gratis for open source | Koden skal være offentlig med en åben licens, og projektet skal godkendes. |
| Azure Artifact Signing | Cirka 10 dollars om måneden | **Kan du ikke få som privatperson.** Privatpersoner skal bo i USA eller Canada. En virksomhed i EU kan godt. |
| OV-certifikat | 150 til 300 dollars om året | Udstederen tjekker, hvem du er, og nøglen skal ligge på en USB-nøgle eller hos udstederen. |
| EV-certifikat | 400 dollars om året eller mere | Giver ikke længere fri bane hos Windows. Ikke pengene værd her. |

Heller ikke et købt certifikat fjerner advarslen med det samme. Windows skal først have set filen nok gange. Forskellen er, at dit navn står der, og at
næste version arver det gode ry. Vil du videre med det, er SignPath det første at prøve, når koden er offentlig.

Kilder: [Code signing options](https://learn.microsoft.com/windows/apps/package-and-deploy/code-signing-options) og
[SmartScreen reputation](https://learn.microsoft.com/windows/apps/package-and-deploy/smartscreen-reputation) hos Microsoft.

## Første gang koden kommer på GitHub

Arbejdsgangene har aldrig kørt på GitHub, for der er ikke noget arkiv endnu. Regn med, at der skal rettes noget de første gange.

**Offentligt eller privat?** På en gratis konto kræver CodeQL, gennemgang af nye pakker og attester, at arkivet er offentligt. Er det privat, springer
arbejdsgangene de dele over og skriver det. Resten virker, men et privat arkiv har
et loft over gratis minutter, og reglerne for `main` og tags nedenfor kræver også, at arkivet er offentligt.

Før koden bliver offentlig:

- [x] Vælg en licens, og læg den i `LICENSE`. Det er MIT: Alle må bruge og ændre koden, men navnet og licensteksten skal følge med.
- [ ] Programmet deler pakker med MIT- og Apache-licens ud. Deres licenstekster skal følge med i zip-filen. Det gør de ikke endnu.
- [ ] Kør `gitleaks` på hele historikken. Når først noget har været offentligt, er det for sent at slette det.

I arkivets indstillinger på GitHub:

- [ ] **Rules → Rulesets:** `main` kan kun ændres med en pull request, og disse skal være grønne: "Byg, format og test", "Hemmeligheder og CPR-numre",
      "Sårbare og forældede pakker" og "Arbejdsgangene selv".
- [ ] **Rules → Rulesets for tags:** `v*` kan hverken flyttes eller slettes. Skal du begynde forfra med en kladde, må du slå reglen fra imens.
- [ ] **General → Releases:** slå uforanderlige udgivelser til ("immutable releases"). Så kan filerne ikke skiftes ud, når de først er udgivet.
- [ ] **Actions → General:** kræv, at handlinger er låst til en fuld SHA, og lad `GITHUB_TOKEN` være kun læse som standard.
- [ ] **Security:** slå Dependabot alerts, Dependabot security updates, Secret scanning med push protection, Private vulnerability reporting og
      Automatic dependency submission til. `SECURITY.md` henviser til den fjerde.
- [ ] Slå CodeQL "default setup" **fra**, hvis GitHub foreslår den. Arbejdsgangen her laver det samme og bygger koden rigtigt.
