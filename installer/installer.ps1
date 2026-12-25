<#
.SYNOPSIS
    Bygger Stifinder og lægger den på computeren, kun for den bruger, der er logget på. Kræver ikke administrator.
.PARAMETER Proev
    Viser, hvad der ville ske, og ændrer ingenting.
.PARAMETER Maalmappe
    Et andet sted end %LOCALAPPDATA%\Programs\Stifinder.
.PARAMETER KunProgram
    Lægger kun filerne i målmappen: ingen genveje, intet i højreklikmenuen, og programmet startes ikke.
#>
[CmdletBinding()]
param(
    [switch]$Proev,
    [string]$Maalmappe,
    [switch]$KunProgram
)

. (Join-Path $PSScriptRoot 'faelles.ps1')

$Rod = Split-Path $PSScriptRoot -Parent
$Projekt = Join-Path $Rod 'src\Stifinder.App\Stifinder.App.csproj'

function Publish-Stifinder([string]$Dotnet, [string]$Mappe) {
    Publish-Projekt $Dotnet $Projekt $Mappe @('-p:PublishReadyToRun=true', '-p:PublishSingleFile=false')
    if (-not (Test-Path -LiteralPath (Join-Path $Mappe 'Stifinder.exe'))) { throw "Der blev bygget, men Stifinder.exe mangler i $Mappe." }
}

function New-Genvej([string]$Mappe, [string]$Program) {
    $skal = New-Object -ComObject WScript.Shell
    $fil = Join-Path $Mappe 'Stifinder.lnk'
    $genvej = $skal.CreateShortcut($fil)
    if ((Test-Path -LiteralPath $fil) -and [IO.Path]::GetFileName($genvej.TargetPath) -ne 'Stifinder.exe') {
        Write-Obs "Der er allerede en genvej til noget andet i $fil. Den er ikke ændret."
        return
    }

    $genvej.TargetPath = $Program
    $genvej.WorkingDirectory = Split-Path $Program -Parent
    $genvej.Description = 'Find dine filer med almindelige ord'
    $genvej.Save()
    Write-Ok "Genvej i $Mappe"
}

$ny = ''
try {
    Write-Host ''
    Write-Host '  Stifinder: installation' -ForegroundColor White
    if ($Proev) { Write-Host '  Prøve: intet bliver ændret.' -ForegroundColor Cyan }
    Write-Host ''

    $Maalmappe = Get-Maalmappe $Maalmappe $StandardMappe
    $Program = Join-Path $Maalmappe 'Stifinder.exe'

    # Everything that can go wrong is looked at before anything is changed.
    if (-not (Test-Path -LiteralPath $Projekt)) { throw "Kildekoden mangler ($Projekt). Pak hele mappen ud, og kør Installer.cmd derfra." }
    if (-not (Test-VoresMappe $Maalmappe)) { throw "$(Get-Afvisning $Maalmappe) Vælg en tom mappe eller en, der ikke findes endnu." }
    if (-not $Proev -and -not $KunProgram -and (Test-PrivatKopi)) {
        throw 'Installationen er startet inde fra et andet program, som har sin egen kopi af Windows'' indstillinger. Stifinder ville ikke dukke op hos dig. Dobbeltklik på Installer.cmd i stedet.'
    }

    $rolle = New-Object Security.Principal.WindowsPrincipal ([Security.Principal.WindowsIdentity]::GetCurrent())
    if ($rolle.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        Write-Obs 'Du kører som administrator. Det er ikke nødvendigt, og Stifinder installeres kun for denne bruger.'
    }

    $dotnet = Find-Dotnet

    # The new version is built beside the old one, so a failed build leaves the old one as it was.
    Invoke-Trin 'bygge Stifinder (første gang tager det et minut eller to)' {
        Repair-Installation $Maalmappe
        $script:ny = New-EgenMappe "$Maalmappe.ny"
        Publish-Stifinder $dotnet $script:ny
        Write-Ok 'Bygget'
    }

    Stop-Stifinder $Program

    Invoke-Trin "lægge programmet i $Maalmappe" {
        Switch-Mappe $script:ny $Maalmappe
        Write-Ok 'Programmet er på plads'
    }

    if (-not $KunProgram) {
        Invoke-Trin 'lave en genvej i Start-menuen' {
            New-Genvej ([Environment]::GetFolderPath('Programs')) $Program
        }

        if (Read-JaNej 'Vil du også have en genvej på skrivebordet?' $true) {
            Invoke-Trin 'lave en genvej på skrivebordet' {
                New-Genvej ([Environment]::GetFolderPath('DesktopDirectory')) $Program
            }
        }

        Invoke-Trin 'tilføje "Åbn i VS Code", "Åbn i IntelliJ", "Åbn i Claude Code", "Vis i programmet Stifinder" og "Ryd op her" til højreklikmenuen' {
            $kode = Invoke-Stifinder $Program '--installer-menu'
            if ($kode -ne 0 -or @(Get-MenuNoegler).Count -eq 0) {
                throw "Programmet er installeret, men højreklikmenuen kunne ikke sættes op (kode $kode). Kør Installer.cmd igen, eller slå menuen til i Stifinders indstillinger."
            }

            Write-Ok 'Højreklikmenuen er klar (i Windows 11 under "Vis flere indstillinger")'
        }

        Invoke-Trin 'starte Stifinder' { Start-Process -FilePath $Program }
    }

    Write-Host ''
    if ($Proev) { Write-Host '  Prøven er slut. Intet er ændret.' -ForegroundColor Cyan }
    else { Write-Host '  Færdig.' -ForegroundColor Green }
    exit 0
}
catch {
    Write-Fejl $_
    if ($ny -and (Test-RigtigMappe $ny)) {
        # The folder was made by this run under a name nobody had, so what is in it came from the build.
        try {
            Write-Filliste $ny @(Get-NytIndhold $ny)
            Remove-VoresFiler $ny
        }
        catch { Write-Obs "Der ligger rester af den nye version i $ny. Mappen kan slettes." }
    }

    exit 1
}
