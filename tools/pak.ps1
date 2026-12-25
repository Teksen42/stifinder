<#
.SYNOPSIS
    Pakker en version: zip, stykliste (SBOM), SHA-256 og udkast til udgivelsesnoter.
.EXAMPLE
    powershell -ExecutionPolicy Bypass -File tools\pak.ps1 -Version 1.2.0
.DESCRIPTION
    Pipelinen udgiv.yml kører netop dette skript, så en udgivelse kan prøves på egen maskine først. Intet bliver lagt op.
    Filerne lander i byggemappen under "udgivelse".

    Programmet kræver, at .NET 10 er installeret (framework-dependent). Så er zip-filen lille, og Windows Update holder
    selve .NET opdateret. ReadyToRun oversætter koden på forhånd, så programmet starter hurtigere.

    SBOM er CycloneDX og ikke SPDX: CycloneDX er lavet til at finde sårbare pakker (OWASP står bag, og værktøjer som
    Dependency-Track og Grype læser det direkte), mens SPDX først og fremmest er lavet til licenser.
#>
param(
    [Parameter(Mandatory = $true)]
    [ValidatePattern('^\d+\.\d+\.\d+(-[0-9A-Za-z][0-9A-Za-z.-]*)?$')]
    [string] $Version
)

. "$PSScriptRoot\faelles.ps1"

$ud = Join-Path (Get-Byggemappe) 'udgivelse'
$navn = "Stifinder-$Version-win-x64"
$mappe = Join-Path $ud $navn
$programmer = 'Stifinder.App', 'Stifinder.Cli'
Clear-Mappe $ud

function Get-Projektfil([string] $Projekt) { return Join-Path $Rod "src\$Projekt\$Projekt.csproj" }

function Assert-Ok([string] $Hvad) {
    if ($LASTEXITCODE -ne 0) { Write-Fejl "$Hvad gik ikke (svarkode $LASTEXITCODE)."; exit 1 }
}

# ContinuousIntegrationBuild og PathMap tager stierne til kildekoden og byggemappen (og dermed brugernavnet) ud af filerne.
$skjulSti = "-p:PathMap=$((Get-Byggemappe).TrimEnd('\'))\=/_byg/"
New-Item -ItemType Directory -Path $mappe | Out-Null
$uens = @()
foreach ($projekt in $programmer) {
    $del = Join-Path $ud $projekt
    & dotnet publish (Get-Projektfil $projekt) -c Release -r win-x64 --self-contained false `
        -p:PublishReadyToRun=true "-p:Version=$Version" -p:ContinuousIntegrationBuild=true $skjulSti `
        -o $del $Byggevalg | Out-Host
    Assert-Ok "Udgivelsen af $projekt"

    # De to programmer deler biblioteker og ligger i én mappe. Det går kun, når de bruger samme version af hvert bibliotek.
    foreach ($fil in Get-ChildItem -LiteralPath $del -Filter *.dll) {
        $findes = Join-Path $mappe $fil.Name
        if (Test-Path -LiteralPath $findes) {
            $foer = (Get-Item -LiteralPath $findes).VersionInfo.FileVersion
            if ($foer -ne $fil.VersionInfo.FileVersion) { $uens += "$($fil.Name) ($foer og $($fil.VersionInfo.FileVersion))" }
        }
    }
    Copy-Item -Path (Join-Path $del '*') -Destination $mappe -Recurse -Force
    Remove-Item -LiteralPath $del -Recurse -Force
}

if ($uens.Count -gt 0) {
    Write-Fejl "Vinduet og kommandolinjen bruger hver sin version af: $($uens -join ', '). Sæt versionen fast i Directory.Packages.props."
    exit 1
}

# Mangler der en fil i pakken, opdages det her og ikke hos den, der henter den.
& (Join-Path $mappe 'stifinder-cli.exe') --help | Out-Null
Assert-Ok 'At starte kommandolinjen fra pakken'

$zip = Join-Path $ud "$navn.zip"
# Windows' egen tar og ikke Compress-Archive: den skriver i PowerShell 5.1 mapper med omvendt skråstreg, som andre programmer snubler over.
& "$env:SystemRoot\System32\tar.exe" -a -c -f $zip -C $ud $navn
Assert-Ok 'Zip-filen'

# Styklisten skal kun have det med, der ligger i zip-filen, og ikke testenes pakker. Derfor en løsning med de to programmer.
$kunUdgivet = Join-Path $ud 'udgivet.slnx'
Set-Tekst $kunUdgivet (@('<Solution>') + @($programmer | ForEach-Object { "  <Project Path=`"$(Get-Projektfil $_)`" />" }) + @('</Solution>'))

Push-Location $PSScriptRoot
try {
    & dotnet tool restore | Out-Null
    Assert-Ok 'At hente værktøjerne'
    & dotnet dotnet-CycloneDX $kunUdgivet --disable-package-restore --output-format Json `
        --set-name Stifinder --set-version $Version --output $ud --filename "$navn.sbom.json" | Out-Host
    Assert-Ok 'Styklisten'
}
finally {
    Pop-Location
}
Remove-Item -LiteralPath $kunUdgivet

# Samme form som sha256sum bruger, så filen kan tjekkes med "sha256sum --check SHA256SUMS.txt".
$filer = @("$navn.zip", "$navn.sbom.json")
Set-Tekst (Join-Path $ud 'SHA256SUMS.txt') @($filer | ForEach-Object {
        '{0}  {1}' -f (Get-FileHash -LiteralPath (Join-Path $ud $_) -Algorithm SHA256).Hash.ToLowerInvariant(), $_
    })

# Udkast til noter: teksten i udgivelsesnoter.md med version og ændringer sat ind. Commits er på dansk, så de kan bruges direkte.
$forrige = @(& git -C $Rod tag --list 'v*' --merged HEAD --sort=-version:refname | Where-Object { $_ -ne "v$Version" }) | Select-Object -First 1
if ($forrige) {
    $aendringer = @("Alt siden $($forrige):", '') + @(& git -C $Rod log --no-merges --reverse '--format=- %s' "$forrige..HEAD")
}
else {
    $aendringer = @('Det er den første udgivelse.')
}

$arkiv = if ($env:GITHUB_REPOSITORY) { $env:GITHUB_REPOSITORY } else { 'Teksen42/stifinder' }
$skabelon = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'udgivelsesnoter.md'))
$noter = $skabelon.Replace('{version}', $Version).Replace('{fil}', $navn).Replace('{arkiv}', $arkiv).Replace('{ændringer}', ($aendringer -join "`n"))
Set-Tekst (Join-Path $ud 'noter.md') @($noter.TrimEnd())

$stoerrelse = '{0:0.0} MB' -f ((Get-Item -LiteralPath $zip).Length / 1MB)
Write-Resume @("## $navn", '', "- Zip: $stoerrelse", '', '```text', (Get-Content -LiteralPath (Join-Path $ud 'SHA256SUMS.txt') -Raw).TrimEnd(), '```')
Write-Host ''
Write-Host "$navn er pakket ($stoerrelse): $ud" -ForegroundColor Green
