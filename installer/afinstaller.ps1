<#
.SYNOPSIS
    Fjerner Stifinder igen: programmet, genvejene, højreklikmenuen og start med Windows. Dine egne filer røres ikke.
.PARAMETER Proev
    Viser, hvad der ville ske, og ændrer ingenting.
.PARAMETER Maalmappe
    Hvor programmet ligger, hvis det ikke er i %LOCALAPPDATA%\Programs\Stifinder.
#>
[CmdletBinding()]
param(
    [switch]$Proev,
    [string]$Maalmappe
)

. (Join-Path $PSScriptRoot 'faelles.ps1')

# The program as the installation left it. Anything else by that name is not started.
function Test-VoresProgram([string]$Program) {
    $mappe = Split-Path $Program -Parent
    $liste = Read-Filliste $mappe
    if ($null -eq $liste) { return $false }
    return @($liste.Filer | Where-Object { $_.Sti -eq 'Stifinder.exe' -and (Get-Nu $mappe $_.Sti) -eq $_.Aftryk }).Count -eq 1
}

function Remove-Menu([string]$Program) {
    if (Test-VoresProgram $Program) { [void](Invoke-Stifinder $Program '--fjern-menu') }

    # The program normally does it. This is for when it is gone or will not start.
    $klasser = [Microsoft.Win32.Registry]::CurrentUser
    foreach ($noegle in @(Get-MenuNoegler)) { $klasser.DeleteSubKeyTree($noegle, $false) }
    $sti = 'Software\Classes\VSCodeContextMenu'
    $vsCode = $klasser.OpenSubKey($sti)
    if ($vsCode) {
        # Our mark is only there when it was Stifinder, and not VS Code's own installer, that switched the entry on.
        $vores = $null -ne $vsCode.GetValue('Stifinder')
        $vsCode.Dispose()
        if ($vores) { $klasser.DeleteSubKeyTree($sti, $false) }
    }

    if (@(Get-MenuNoegler).Count -gt 0) { throw 'Højreklikmenuen kunne ikke fjernes.' }
}

function Remove-Autostart {
    foreach ($sti in 'Software\Microsoft\Windows\CurrentVersion\Run', 'Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run') {
        $noegle = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey($sti, $true)
        if ($noegle) {
            $noegle.DeleteValue($AutostartNavn, $false)
            $noegle.Dispose()
        }
    }
}

# A shortcut the user has made to something else with the same name stays.
function Get-VoresGenveje([string]$Program) {
    $skal = New-Object -ComObject WScript.Shell
    foreach ($mappe in [Environment]::GetFolderPath('Programs'), [Environment]::GetFolderPath('DesktopDirectory')) {
        $fil = Join-Path $mappe 'Stifinder.lnk'
        if ((Test-Path -LiteralPath $fil) -and $skal.CreateShortcut($fil).TargetPath -eq $Program) { $fil }
    }
}

try {
    Write-Host ''
    Write-Host '  Stifinder: fjern programmet' -ForegroundColor White
    if ($Proev) { Write-Host '  Prøve: intet bliver ændret.' -ForegroundColor Cyan }
    Write-Host ''

    $Maalmappe = Get-Maalmappe $Maalmappe $StandardMappe
    $Program = Join-Path $Maalmappe 'Stifinder.exe'
    if (-not (Test-VoresMappe $Maalmappe)) {
        throw "$(Get-Afvisning $Maalmappe) Er det alligevel Stifinder, så slet eller omdøb selv mappen, og kør Afinstaller.cmd igen for at få ryddet resten op."
    }

    if (-not $Proev -and (Test-PrivatKopi)) {
        throw 'Afinstallationen er startet inde fra et andet program, som har sin egen kopi af Windows'' indstillinger. Dobbeltklik på Afinstaller.cmd i stedet.'
    }

    if (-not (Test-Path -LiteralPath $Program)) { Write-Obs "Programmet er ikke i $Maalmappe. Resten bliver ryddet op alligevel." }
    if (-not (Read-JaNej 'Vil du fjerne Stifinder fra computeren?' $Proev)) {
        Write-Host '  Intet er ændret.'
        exit 0
    }

    Stop-Stifinder $Program
    Invoke-Trin 'fjerne Stifinder fra højreklikmenuen' {
        Remove-Menu $Program
        Write-Ok 'Højreklikmenuen er ryddet'
    }
    Invoke-Trin 'fjerne start med Windows' {
        Remove-Autostart
        Write-Ok 'Starter ikke længere med Windows'
    }
    if (Get-AppxPackage -Name 'Stifinder.FoersteMenu') {
        Invoke-Trin 'fjerne "Åbn i IntelliJ" fra den første højreklikmenu (kræver administrator)' {
            & (Join-Path $PSHOME 'powershell.exe') -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'foerste-menu\foerste-menu.ps1') -Fjern
            if ($LASTEXITCODE -ne 0) { throw 'Linjen i den første højreklikmenu kunne ikke fjernes. Kør Afinstaller.cmd igen.' }
        }
    }

    foreach ($genvej in @(Get-VoresGenveje $Program)) {
        Invoke-Trin "fjerne genvejen $genvej" { Remove-Item -LiteralPath $genvej -Force }
    }

    if (Test-Path -LiteralPath $Maalmappe) {
        Invoke-Trin "fjerne programmet i $Maalmappe" {
            Remove-Program $Maalmappe
            Write-Ok 'Programmet er fjernet'
        }
    }

    $data = if ($env:STIFINDER_DATA) { $env:STIFINDER_DATA } else { Join-Path $env:LOCALAPPDATA 'Stifinder' }
    if (Test-Path -LiteralPath $data) {
        Write-Host ''
        Write-Trin "I $data ligger søgeindekset, dine indstillinger, din nøgle til Claude og historikken over oprydninger."
        Write-Trin 'Sletter du det, kan gamle oprydninger ikke længere fortrydes. Dine egne filer røres ikke.'
        if (Read-JaNej 'Skal det også slettes?' $false) {
            Invoke-Trin "slette Stifinders egne filer i $data" {
                Remove-Data $data
                Write-Ok 'Indeks og indstillinger er slettet'
            }
        }
        else { Write-Trin 'Det bliver liggende, så du kan installere igen og fortsætte.' }
    }

    $klassisk = @('{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}', '{51668040-5e31-4023-bbe3-149163bd80f1}' |
        ForEach-Object { "Software\Classes\CLSID\$_" } |
        Where-Object { Test-Path -LiteralPath "HKCU:\$_\InprocServer32" })
    if ($klassisk.Count -gt 0) {
        Write-Obs 'Windows'' gamle højreklikmenu er slået til og er ikke ændret. Vil du have den nye tilbage, så slet dette i Registreringseditor, og genstart computeren:'
        $klassisk | ForEach-Object { Write-Trin "    HKEY_CURRENT_USER\$_" }
    }

    Write-Host ''
    if ($Proev) { Write-Host '  Prøven er slut. Intet er ændret.' -ForegroundColor Cyan }
    else { Write-Host '  Stifinder er fjernet.' -ForegroundColor Green }
    exit 0
}
catch {
    Write-Fejl $_
    exit 1
}
