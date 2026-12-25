<#
.SYNOPSIS
    Fejler, hvis en NuGet-pakke har et kendt sikkerhedshul, også når pakken kun er med, fordi en anden bruger den.
.DESCRIPTION
    "dotnet list package --vulnerable" svarer 0, selv når den finder noget. Derfor læses fundene her og bliver til en fejl.
    Forældede pakker (deprecated), vi selv har valgt, er også en fejl. Er de kommet med gennem en anden pakke, er det en advarsel,
    for dem kan vi ikke skifte ud.
    Svarkoder: 0 = i orden, 1 = der er fund, 2 = kunne ikke tjekkes (for eksempel uden net). 2 er også en fejl.
#>
param([string] $Projekt)

. "$PSScriptRoot\faelles.ps1"
if (-not $Projekt) { $Projekt = $Loesning }

function Get-Egenskab($Objekt, [string] $Navn) {
    $egenskab = $Objekt.PSObject.Properties[$Navn]
    if ($egenskab) { return $egenskab.Value }
}

function Get-Pakkefund([ValidateSet('--vulnerable', '--deprecated')] [string] $Valg) {
    $tekst = (& dotnet list $Projekt package $Valg --include-transitive --format json | Out-String).Trim()
    $kode = $LASTEXITCODE
    try { $svar = $tekst | ConvertFrom-Json } catch { $svar = $null }

    $problemer = @(if ($svar) { Get-Egenskab $svar 'problems' | Where-Object { $_ } | ForEach-Object { $_.text } })
    if ($kode -ne 0 -or -not $svar -or -not (Get-Egenskab $svar 'projects') -or $problemer.Count -gt 0) {
        Write-Fejl "Pakkerne kunne ikke tjekkes ($Valg, svarkode $kode). $($problemer -join ' ')"
        if (-not $svar) { Write-Host $tekst }
        exit 2
    }

    foreach ($projektet in $svar.projects) {
        foreach ($ramme in @(Get-Egenskab $projektet 'frameworks' | Where-Object { $_ })) {
            foreach ($slags in 'topLevelPackages', 'transitivePackages') {
                foreach ($pakke in @(Get-Egenskab $ramme $slags | Where-Object { $_ })) {
                    [pscustomobject]@{
                        Projekt = [IO.Path]::GetFileNameWithoutExtension($projektet.path)
                        Pakke   = "$($pakke.id) $($pakke.resolvedVersion)"
                        Direkte = $slags -eq 'topLevelPackages'
                        Huller  = @(Get-Egenskab $pakke 'vulnerabilities' | Where-Object { $_ })
                        Grunde  = @(Get-Egenskab $pakke 'deprecationReasons' | Where-Object { $_ }) -join ', '
                    }
                }
            }
        }
    }
}

$sikkerhedshuller = @(Get-Pakkefund '--vulnerable')
$foraeldede = @(Get-Pakkefund '--deprecated')
$resume = @('## Pakker', '')
$antal = 0

foreach ($gruppe in @($sikkerhedshuller | Group-Object Pakke)) {
    $antal++
    $huller = @($gruppe.Group[0].Huller | ForEach-Object { "$($_.severity): $($_.advisoryurl)" }) -join ', '
    $linje = "Sikkerhedshul i $($gruppe.Name) (bruges af $(@($gruppe.Group.Projekt | Sort-Object -Unique) -join ', ')). $huller"
    Write-Fejl $linje
    $resume += "- $linje"
}

foreach ($gruppe in @($foraeldede | Group-Object Pakke)) {
    $direkte = @($gruppe.Group | Where-Object { $_.Direkte }).Count -gt 0
    $linje = "Forældet pakke: $($gruppe.Name) ($($gruppe.Group[0].Grunde))."
    if ($direkte) { $antal++; Write-Fejl $linje } else { $linje += ' Den er med gennem en anden pakke.'; Write-Advarsel $linje }
    $resume += "- $linje"
}

if ($antal -eq 0) {
    $resume += 'Ingen kendte sikkerhedshuller og ingen forældede pakker, vi selv har valgt.'
    Write-Host 'Ingen kendte sikkerhedshuller i pakkerne.'
}

Write-Resume $resume
if ($antal -gt 0) { exit 1 }
