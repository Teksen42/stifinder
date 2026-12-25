# Fælles for skripterne i tools/. Skal virke i Windows PowerShell 5.1, som følger med Windows.

Set-StrictMode -Version 3
$ErrorActionPreference = 'Stop'

try { [Console]::OutputEncoding = New-Object Text.UTF8Encoding $false } catch { Write-Verbose 'Ingen konsol at sætte tegnsæt på.' }

$Rod = Split-Path -Parent $PSScriptRoot
$Loesning = Join-Path $Rod 'Stifinder.slnx'

# Fælles for alle byggekommandoer: højst fire ad gangen, og ingen processer, der bliver liggende bagefter.
$Byggevalg = @('-m:4', '-nodeReuse:false')

$env:DOTNET_NOLOGO = 'true'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = 'true'
$env:DOTNET_COVERAGE_TELEMETRY_OPTOUT = '1'

# NuGet tjekker selv for sikkerhedshuller, når pakkerne hentes, og en advarsel er en fejl. Så kunne koden pludselig ikke bygges,
# fordi nogen har fundet et hul i en pakke. Her er byg og pakketjek to forskellige svar, og pakketjek.ps1 står for det sidste.
$env:NuGetAudit = 'false'

# Samme regel som i Directory.Build.props: uden for kildemappen, så OneDrive ikke synkroniserer byggefiler.
function Get-Byggemappe {
    if ($env:STIFINDER_ARTIFACTS) { return [IO.Path]::GetFullPath($env:STIFINDER_ARTIFACTS) }
    return Join-Path ([IO.Path]::GetTempPath()) 'stifinder-build'
}

function Clear-Mappe([string] $Sti) {
    if (Test-Path -LiteralPath $Sti) { Remove-Item -LiteralPath $Sti -Recurse -Force }
    New-Item -ItemType Directory -Path $Sti -Force | Out-Null
}

# UTF-8 uden BOM og med LF, så sha256sum og GitHub kan læse det. Set-Content i 5.1 kan ikke det.
function Set-Tekst([string] $Sti, [string[]] $Linjer) {
    [IO.File]::WriteAllText($Sti, (($Linjer -join "`n") + "`n"), (New-Object Text.UTF8Encoding $false))
}

# Opsummeringen, der står øverst på siden for kørslen på GitHub. Lokalt sker der ingenting.
function Write-Resume([string[]] $Linjer) {
    if ($env:GITHUB_STEP_SUMMARY) {
        [IO.File]::AppendAllText($env:GITHUB_STEP_SUMMARY, (($Linjer -join "`n") + "`n`n"), (New-Object Text.UTF8Encoding $false))
    }
}

function Write-Fejl([string] $Tekst) {
    if ($env:GITHUB_ACTIONS) { Write-Host "::error::$Tekst" } else { Write-Host $Tekst -ForegroundColor Red }
}

function Write-Advarsel([string] $Tekst) {
    if ($env:GITHUB_ACTIONS) { Write-Host "::warning::$Tekst" } else { Write-Host $Tekst -ForegroundColor Yellow }
}
