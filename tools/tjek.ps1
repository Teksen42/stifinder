<#
.SYNOPSIS
    Kører det samme som pipelinen på GitHub, så fejl findes, før der skubbes.
.EXAMPLE
    powershell -ExecutionPolicy Bypass -File tools\tjek.ps1
.DESCRIPTION
    Byg (advarsler er fejl), format, test med dækning og sårbare pakker. CodeQL, gitleaks og zizmor kører kun på GitHub.
    Svarkode 0 = klar til at skubbe, 1 = noget skal rettes.
#>
param()

. "$PSScriptRoot\faelles.ps1"

$trin = New-Object Collections.Generic.List[object]

function Invoke-Trin([string] $Navn, [scriptblock] $Arbejde, [string] $Raad) {
    Write-Host ''
    Write-Host "== $Navn" -ForegroundColor Cyan
    $ur = [Diagnostics.Stopwatch]::StartNew()
    $global:LASTEXITCODE = 0
    & $Arbejde | Out-Host
    $ok = $LASTEXITCODE -eq 0
    $trin.Add([pscustomobject]@{ Navn = $Navn; Ok = $ok; Sekunder = [int] $ur.Elapsed.TotalSeconds; Raad = $Raad })
    if (-not $ok) { Write-Fejl "$Navn gik ikke." }
}

# Skripterne kører i deres egen proces, så deres "exit" ikke lukker dette skript.
function Invoke-Skript([string] $Navn) {
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot $Navn)
}

Invoke-Trin 'Byg' { & dotnet build $Loesning -c Release -warnaserror $Byggevalg } 'Ret fejlene ovenfor. Advarsler tæller som fejl.'
$bygget = $trin[0].Ok

if ($bygget) {
    Invoke-Trin 'Format' { & dotnet format $Loesning --verify-no-changes --no-restore } 'Kør "dotnet format Stifinder.slnx", og se ændringerne igennem.'
    Invoke-Trin 'Test og dækning' { Invoke-Skript 'test.ps1' } 'Se "Fejlede test" ovenfor.'
    Invoke-Trin 'Pakker' { Invoke-Skript 'pakketjek.ps1' } 'Hæv versionen i Directory.Packages.props. Uden net kan pakkerne ikke tjekkes.'
}

Write-Host ''
Write-Host 'Resultat' -ForegroundColor Cyan
foreach ($t in $trin) {
    $farve = if ($t.Ok) { 'Green' } else { 'Red' }
    $svar = if ($t.Ok) { 'ok' } else { 'FEJL' }
    Write-Host ('  {0,-16} {1,-5} {2,4} s' -f $t.Navn, $svar, $t.Sekunder) -ForegroundColor $farve
    if (-not $t.Ok) { Write-Host "                   $($t.Raad)" }
}

Write-Host ''
if (-not $bygget) { Write-Host 'Programmet kan ikke bygges, så resten blev ikke kørt.' -ForegroundColor Red; exit 1 }
if (@($trin | Where-Object { -not $_.Ok }).Count -gt 0) { Write-Host 'Ikke klar: ret det, der står FEJL ud for, og kør igen.' -ForegroundColor Red; exit 1 }
Write-Host 'Alt er i orden. Du kan skubbe.' -ForegroundColor Green
