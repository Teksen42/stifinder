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

function Find-Dotnet {
    $hentes = 'Hent ".NET 10 SDK" (x64) på https://dotnet.microsoft.com/download/dotnet/10.0, installér den, og prøv igen.'
    $fundet = Get-Command 'dotnet.exe' -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    $dotnet = if ($fundet) { $fundet.Source } else { Join-Path $env:ProgramFiles 'dotnet\dotnet.exe' }
    if (-not (Test-Path -LiteralPath $dotnet)) { throw "Stifinder skal bygges med .NET 10 SDK, og den er ikke på computeren. $hentes" }

    $sdk = @(& $dotnet --list-sdks | Where-Object { $_ -match '^10\.' } | Select-Object -Last 1)
    if ($sdk.Count -eq 0) { throw "Der er .NET på computeren, men ikke .NET 10 SDK. $hentes" }

    Write-Ok ".NET SDK $(($sdk[0] -split ' ')[0])"
    return $dotnet
}

function Publish-Stifinder([string]$Dotnet, [string]$Mappe) {
    # Visual Studio and others can leave these behind, and they would build something else than asked for.
    foreach ($navn in 'Configuration', 'Platform', 'OutDir', 'OutputPath') {
        Remove-Item -LiteralPath "Env:$navn" -ErrorAction SilentlyContinue
    }

    $argumenter = @(
        'publish', $Projekt,
        '--configuration', 'Release',
        '--runtime', 'win-x64',
        '--self-contained', 'false',
        '-p:PublishReadyToRun=true',
        '-p:PublishSingleFile=false',
        '--output', $Mappe,
        '-nologo')
    $udskrift = @(& $Dotnet @argumenter)
    if ($LASTEXITCODE -ne 0) {
        $log = Join-Path $env:TEMP 'stifinder-installation.log'
        [IO.File]::WriteAllLines($log, [string[]]$udskrift)
        $udskrift | Where-Object { $_ -match 'error' } | Select-Object -Unique -First 8 | ForEach-Object { Write-Host "    $_" }
        throw "Stifinder kunne ikke bygges. Hele forklaringen ligger i $log"
    }

    if (-not (Test-Path -LiteralPath (Join-Path $Mappe 'Stifinder.exe'))) { throw "Der blev bygget, men Stifinder.exe mangler i $Mappe." }
}

# The new version is built beside the old one and swapped in at the end, so a failed build leaves the old one working.
function Switch-Mappe([string]$Ny, [string]$Maal) {
    $gammel = "$Maal.gammel"
    if (Test-Path -LiteralPath $gammel) { Remove-Item -LiteralPath $gammel -Recurse -Force }
    $harGammel = Test-Path -LiteralPath $Maal
    if ($harGammel) { Move-Item -LiteralPath $Maal -Destination $gammel }
    try {
        Move-Item -LiteralPath $Ny -Destination $Maal
    }
    catch {
        if ($harGammel) { Move-Item -LiteralPath $gammel -Destination $Maal }
        throw
    }

    if ($harGammel) { Remove-Item -LiteralPath $gammel -Recurse -Force }
}

function New-Genvej([string]$Mappe, [string]$Program) {
    $skal = New-Object -ComObject WScript.Shell
    $genvej = $skal.CreateShortcut((Join-Path $Mappe 'Stifinder.lnk'))
    $genvej.TargetPath = $Program
    $genvej.WorkingDirectory = Split-Path $Program -Parent
    $genvej.Description = 'Find dine filer med almindelige ord'
    $genvej.Save()
}

try {
    Write-Host ''
    Write-Host '  Stifinder: installation' -ForegroundColor White
    if ($Proev) { Write-Host '  Prøve: intet bliver ændret.' -ForegroundColor Cyan }
    Write-Host ''

    if (-not $Maalmappe) { $Maalmappe = $StandardMappe }
    $Maalmappe = [IO.Path]::GetFullPath($Maalmappe).TrimEnd('\')
    $Program = Join-Path $Maalmappe 'Stifinder.exe'

    # Everything that can go wrong is looked at before anything is changed.
    if (-not (Test-Path -LiteralPath $Projekt)) { throw "Kildekoden mangler ($Projekt). Pak hele mappen ud, og kør Installer.cmd derfra." }
    if (-not (Test-VoresMappe $Maalmappe)) { throw "Mappen $Maalmappe er i brug af noget andet end Stifinder. Den er ikke rørt." }
    if (-not $Proev -and -not $KunProgram -and (Test-PrivatKopi)) {
        throw 'Installationen er startet inde fra et andet program, som har sin egen kopi af Windows'' indstillinger. Stifinder ville ikke dukke op hos dig. Dobbeltklik på Installer.cmd i stedet.'
    }

    $rolle = New-Object Security.Principal.WindowsPrincipal ([Security.Principal.WindowsIdentity]::GetCurrent())
    if ($rolle.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        Write-Obs 'Du kører som administrator. Det er ikke nødvendigt, og Stifinder installeres kun for denne bruger.'
    }

    $dotnet = Find-Dotnet
    $ny = "$Maalmappe.ny"

    Invoke-Trin 'bygge Stifinder (første gang tager det et minut eller to)' {
        if (Test-Path -LiteralPath $ny) { Remove-Item -LiteralPath $ny -Recurse -Force }
        [void](New-Item -ItemType Directory -Path $ny -Force)
        Publish-Stifinder $dotnet $ny
        Write-Ok 'Bygget'
    }

    Stop-Stifinder $Program

    Invoke-Trin "lægge programmet i $Maalmappe" {
        Switch-Mappe $ny $Maalmappe
        Write-Ok 'Programmet er på plads'
    }

    if (-not $KunProgram) {
        Invoke-Trin 'lave en genvej i Start-menuen' {
            New-Genvej ([Environment]::GetFolderPath('Programs')) $Program
            Write-Ok 'Genvej i Start-menuen'
        }

        if (Read-JaNej 'Vil du også have en genvej på skrivebordet?' $true) {
            Invoke-Trin 'lave en genvej på skrivebordet' {
                New-Genvej ([Environment]::GetFolderPath('DesktopDirectory')) $Program
                Write-Ok 'Genvej på skrivebordet'
            }
        }

        Invoke-Trin 'tilføje "Åbn i VS Code", "Åbn i IntelliJ", "Vis i Stifinder" og "Ryd op her" til højreklikmenuen' {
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
    if (-not $Proev -and (Test-Path 'variable:ny') -and (Test-Path -LiteralPath $ny)) {
        Remove-Item -LiteralPath $ny -Recurse -Force -ErrorAction SilentlyContinue
    }

    exit 1
}
