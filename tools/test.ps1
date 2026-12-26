<#
.SYNOPSIS
    Kører alle test, måler dækningen og fejler, hvis en test fejler, eller dækningen er under gulvet.
.DESCRIPTION
    Bygger ikke selv: kør "dotnet build Stifinder.slnx -c Release" først, eller brug tjek.ps1, der gør det hele.
    dotnet-coverage lægger sig uden om "dotnet test". Så er nye testprojekter med af sig selv, og der kommer én
    samlet rapport, uden at hvert projekt skal have en pakke til dækning.

    Projekterne kører efter hinanden. Hvert af dem bruger alle kerner i forvejen, og flere test måler, at programmet
    svarer eller giver op i tide. Kører projekterne oven i hinanden på GitHubs fire kerner, fejler de på skift.
#>
param([string] $Konfiguration = 'Release')

. "$PSScriptRoot\faelles.ps1"

# Gulvet for linjer i procent. Det skal kun op: når dækningen er steget, så sæt tallet lige under den nye måling.
# Vinduet (projektet Stifinder) vises uden gulv. XAML afprøves ved at bruge programmet, og et krav dér giver kun test, der måler sig selv.
$Gulve = @{ 'Stifinder.Core' = 90; 'Stifinder.Preview' = 85 }

function Format-Procent([double] $Andel) { return ('{0:0.0} %' -f ($Andel * 100)) }

$resultater = Join-Path (Get-Byggemappe) 'testresultater'
Clear-Mappe $resultater
$daekning = Join-Path $resultater 'daekning.cobertura.xml'

Push-Location $PSScriptRoot
try {
    & dotnet tool restore | Out-Null
    if ($LASTEXITCODE -ne 0) {
        Write-Fejl 'Værktøjerne i tools/.config/dotnet-tools.json kunne ikke hentes. Er der net?'
        exit 2
    }

    & dotnet dotnet-coverage collect --nologo --settings daekning.config.xml --output-format cobertura --output $daekning -- `
        dotnet test --solution ..\Stifinder.slnx --configuration $Konfiguration --no-build --results-directory $resultater `
        --max-parallel-test-modules 1 --report-xunit-trx --no-progress --timeout 10m
    $testkode = $LASTEXITCODE
}
finally {
    Pop-Location
}

$fejl = @()
$resume = @('## Test', '', '| Projekt | Bestået | Fejlet | Sprunget over |', '|---|---:|---:|---:|')
$fejlede = @()

foreach ($fil in @(Get-ChildItem -LiteralPath $resultater -Filter *.trx -Recurse)) {
    $trx = New-Object Xml.XmlDocument
    $trx.Load($fil.FullName)
    $ns = New-Object Xml.XmlNamespaceManager $trx.NameTable
    $ns.AddNamespace('t', 'http://microsoft.com/schemas/VisualStudio/TeamTest/2010')

    $metode = $trx.SelectSingleNode('//t:TestMethod', $ns)
    $projekt = if ($metode) { [IO.Path]::GetFileNameWithoutExtension($metode.GetAttribute('codeBase')) } else { $fil.BaseName }
    $bestaaet = $trx.SelectNodes('//t:UnitTestResult[@outcome="Passed"]', $ns).Count
    # NotRunnable er test med Explicit = true. De køres kun i hånden og er ikke fejlet.
    $sprunget = $trx.SelectNodes('//t:UnitTestResult[@outcome="NotExecuted" or @outcome="NotRunnable"]', $ns).Count
    $daarlige = @($trx.SelectNodes('//t:UnitTestResult[@outcome!="Passed" and @outcome!="NotExecuted" and @outcome!="NotRunnable"]', $ns))
    $resume += "| $projekt | $bestaaet | $($daarlige.Count) | $sprunget |"
    foreach ($test in $daarlige) {
        $besked = $test.SelectSingleNode('.//t:ErrorInfo/t:Message', $ns)
        $fejlede += [pscustomobject]@{ Navn = $test.GetAttribute('testName'); Besked = if ($besked) { $besked.InnerText } else { '' } }
    }
}

if ($testkode -ne 0) { $fejl += "Test fejlede (svarkode $testkode fra dotnet test)." }
elseif ($fejlede.Count -gt 0) { $fejl += "Rapporten har $($fejlede.Count) fejlede test, selv om dotnet test sagde, at alt gik godt." }
if ($fejlede.Count -gt 0) {
    $resume += @('', '### Fejlede test', '')
    foreach ($test in $fejlede) {
        $resume += @("- $($test.Navn)", '', '  ```text')
        $resume += @($test.Besked -split "`r?`n" | ForEach-Object { "  $_" })
        $resume += '  ```'
    }
}

$resume += @('', '## Dækning', '', '| Projekt | Linjer | Grene | Gulv for linjer |', '|---|---:|---:|---:|')
$maalt = @{}
if (Test-Path -LiteralPath $daekning) {
    $rapport = New-Object Xml.XmlDocument
    $rapport.Load($daekning)
    foreach ($pakke in $rapport.SelectNodes('/coverage/packages/package')) {
        # Tallene i filen har punktum som komma, uanset hvad Windows er sat til.
        $linjer = [double]::Parse($pakke.GetAttribute('line-rate'), [Globalization.CultureInfo]::InvariantCulture)
        $grene = [double]::Parse($pakke.GetAttribute('branch-rate'), [Globalization.CultureInfo]::InvariantCulture)
        $navn = $pakke.GetAttribute('name')
        $maalt[$navn] = $linjer * 100
        $gulv = if ($Gulve.ContainsKey($navn)) { "$($Gulve[$navn]) %" } else { 'intet' }
        $resume += "| $navn | $(Format-Procent $linjer) | $(Format-Procent $grene) | $gulv |"
    }
}

foreach ($navn in $Gulve.Keys) {
    if (-not $maalt.ContainsKey($navn)) {
        $fejl += "Dækningen af $navn blev ikke målt."
    }
    elseif ($maalt[$navn] -lt $Gulve[$navn]) {
        $fejl += "Dækningen af $navn er $('{0:0.0}' -f $maalt[$navn]) %, og gulvet er $($Gulve[$navn]) %. Skriv test til det nye, i stedet for at sænke gulvet."
    }
}

Write-Resume $resume
Write-Host ''
$resume | Where-Object { $_ -notmatch '^\|-' -and $_ -ne '' } | ForEach-Object { Write-Host $_ }
Write-Host ''
foreach ($linje in $fejl) { Write-Fejl $linje }
if ($fejl.Count -gt 0) { exit 1 }
