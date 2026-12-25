# Shared by installer.ps1 and afinstaller.ps1. Works in Windows PowerShell 5.1, which every Windows 11 has.
# The file is UTF-8 with BOM. Without the BOM, PowerShell 5.1 reads æøå as something else.

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 2

. (Join-Path $PSScriptRoot 'filliste.ps1')

$StandardMappe = Join-Path $env:LOCALAPPDATA 'Programs\Stifinder'

# The same names as in src/Stifinder.Core/Windows/ShellMenu.cs and Autostart.cs. A test compares them.
$MenuSteder = 'Directory\shell', 'Directory\Background\shell', 'Drive\shell', '*\shell'
$MenuNavne = 'Stifinder.1.VsCode', 'Stifinder.2.IntelliJ', 'Stifinder.21.Claude', 'Stifinder.22.ClaudeTerminal', 'Stifinder.3.Vis', 'Stifinder.4.RydOp'
$AutostartNavn = 'Stifinder'

function Write-Trin([string]$Tekst) { Write-Host "  $Tekst" }

function Write-Ok([string]$Tekst) { Write-Host "  OK  $Tekst" -ForegroundColor Green }

function Write-Obs([string]$Tekst) { Write-Host "  OBS $Tekst" -ForegroundColor Yellow }

# Says what is about to happen and does it. With -Proev it only says it.
function Invoke-Trin([string]$Tekst, [scriptblock]$Handling) {
    if ($script:Proev) {
        Write-Host "  [prøve] Ville nu: $Tekst" -ForegroundColor Cyan
        return
    }

    Write-Trin "$Tekst ..."
    & $Handling
}

function Read-JaNej([string]$Spoergsmaal, [bool]$Standard) {
    if ($script:Proev) {
        Write-Host "  [prøve] Ville spørge: $Spoergsmaal" -ForegroundColor Cyan
        return $Standard
    }

    $valg = if ($Standard) { 'J/n' } else { 'j/N' }
    while ($true) {
        $svar = Read-Host "  $Spoergsmaal ($valg)"
        if ($null -eq $svar -or $svar.Trim() -eq '') { return $Standard }
        if ($svar.Trim() -match '^(j|ja)$') { return $true }
        if ($svar.Trim() -match '^(n|nej)$') { return $false }
        Write-Host '  Svar j eller n.'
    }
}

# Apps from the Microsoft Store have a private copy of AppData and the registry. Started from inside such an app, for
# example an AI assistant's terminal, everything would look right here, and nothing would be there for the user.
function Test-PrivatKopi {
    if (-not ('Stifinder.Sti' -as [type])) {
        Add-Type -Namespace Stifinder -Name Sti -MemberDefinition @'
[System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
public static extern uint GetFinalPathNameByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle file, System.Text.StringBuilder path, uint length, uint flags);
'@
    }

    $fil = Join-Path $env:LOCALAPPDATA ('stifinder-' + [guid]::NewGuid().ToString('N') + '.tmp')
    $strøm = [IO.File]::Create($fil)
    try {
        $sti = New-Object Text.StringBuilder 2048
        [void][Stifinder.Sti]::GetFinalPathNameByHandle($strøm.SafeFileHandle, $sti, 2048, 0)
        return $sti.ToString() -like '*\Packages\*\LocalCache\*'
    }
    finally {
        $strøm.Dispose()
        [IO.File]::Delete($fil)
    }
}

function Get-KoerendeStifinder([string]$Program) {
    # Only the installed program. One started from Visual Studio or a build folder is left alone.
    Get-Process -Name 'Stifinder' -ErrorAction SilentlyContinue | Where-Object {
            $sti = try { $_.Path } catch { $null }
            $sti -and $sti -eq $Program
        }
}

function Stop-Stifinder([string]$Program) {
    if (@(Get-KoerendeStifinder $Program).Count -eq 0) { return }

    Invoke-Trin 'lukke Stifinder, som kører lige nu' {
        Get-KoerendeStifinder $Program | ForEach-Object { [void]$_.CloseMainWindow() }
        $frist = (Get-Date).AddSeconds(4)
        while (@(Get-KoerendeStifinder $Program).Count -gt 0 -and (Get-Date) -lt $frist) { Start-Sleep -Milliseconds 200 }

        # Closing the window only sends the program to the tray, so it is normally still there.
        if (@(Get-KoerendeStifinder $Program).Count -gt 0) {
            Write-Trin 'Stifinder ligger stadig ved uret. Er den i gang med en oprydning, så vent, til den er færdig.'
            if (-not (Read-JaNej 'Må den lukkes nu?' $true)) {
                throw 'Stifinder kører stadig. Luk den selv ved uret nederst til højre, og prøv igen.'
            }

            Get-KoerendeStifinder $Program | Stop-Process -Force
            Start-Sleep -Milliseconds 700
        }

        if (@(Get-KoerendeStifinder $Program).Count -gt 0) { throw 'Stifinder kunne ikke lukkes. Genstart computeren, og prøv igen.' }
    }
}

# Runs the program with one argument, without a window, and returns its exit code.
function Invoke-Stifinder([string]$Program, [string]$Argument) {
    $proces = Start-Process -FilePath $Program -ArgumentList $Argument -PassThru
    [void]$proces.Handle    # Otherwise PowerShell 5.1 forgets the exit code.
    if (-not $proces.WaitForExit(30000)) {
        $proces.Kill()
        return -1
    }

    return $proces.ExitCode
}

# The menu keys that exist. .NET is used because PowerShell reads the * in "*\shell" as a wildcard.
function Get-MenuNoegler {
    foreach ($sted in $MenuSteder) {
        foreach ($navn in $MenuNavne) {
            $sti = "Software\Classes\$sted\$navn"
            $noegle = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey($sti)
            if ($noegle) {
                $noegle.Dispose()
                $sti
            }
        }
    }
}

# The folder as a whole path, or a refusal when it cannot hold the program.
function Get-Maalmappe([string]$Oenske, [string]$Standard) {
    $mappe = [IO.Path]::GetFullPath($(if ($Oenske) { $Oenske } else { $Standard }))
    if ($mappe -eq [IO.Path]::GetPathRoot($mappe)) { throw "$mappe er et helt drev. Vælg en mappe til Stifinder." }

    # OneDrive marks its folders like links, and it may take the files off the computer again.
    foreach ($sky in $env:OneDrive, $env:OneDriveConsumer, $env:OneDriveCommercial | Where-Object { $_ }) {
        if ("$mappe\".StartsWith($sky.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase)) { throw "$mappe ligger i OneDrive. Et program skal ligge på selve computeren, så vælg en anden mappe." }
    }

    return $mappe.TrimEnd('\')
}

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

function Publish-Projekt([string]$Dotnet, [string]$Projektfil, [string]$Mappe, [string[]]$Ekstra) {
    # Visual Studio and others can leave these behind, and they would build something else than asked for.
    foreach ($navn in 'Configuration', 'Platform', 'OutDir', 'OutputPath') {
        Remove-Item -LiteralPath "Env:$navn" -ErrorAction SilentlyContinue
    }

    $argumenter = @(
        'publish', $Projektfil,
        '--configuration', 'Release',
        '--runtime', 'win-x64',
        '--self-contained', 'false',
        '--output', $Mappe,
        '-nologo') + @($Ekstra)
    $udskrift = @(& $Dotnet @argumenter)
    if ($LASTEXITCODE -ne 0) {
        $log = Join-Path $env:TEMP 'stifinder-installation.log'
        [IO.File]::WriteAllLines($log, [string[]]$udskrift)
        if ($udskrift -match 'error NU1301') {
            throw "Computeren kunne ikke få fat i nuget.org, hvor de dele, Stifinder bygges af, bliver hentet første gang. Se efter, om du er på nettet, og prøv igen. Hele forklaringen ligger i $log"
        }

        $udskrift | Where-Object { $_ -match 'error' } | Select-Object -Unique -First 8 | ForEach-Object { Write-Host "    $_" }
        throw "Det kunne ikke bygges. Hele forklaringen ligger i $log"
    }
}

function Write-Fejl($Fejl) {
    Write-Host ''
    Write-Host '  Det lykkedes ikke.' -ForegroundColor Red
    # The inner one. Around it PowerShell says which .NET method was called, in English.
    Write-Host "  $($Fejl.Exception.GetBaseException().Message)" -ForegroundColor Red
    if ($env:STIFINDER_FEJLSOEG) { Write-Host $Fejl.ScriptStackTrace }
}
