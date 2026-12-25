<#
.SYNOPSIS
    Ekstra, og ikke nødvendigt: lægger "Åbn i IntelliJ" i den første højreklikmenu i Windows 11.
.DESCRIPTION
    Windows 11 viser kun linjer i den første menu fra apps med en pakke. Her laves en lille pakke uden signatur, som
    peger på et program i din egen mappe. Der tilføjes ikke noget certifikat, og udviklertilstand slås ikke til. Windows
    kræver til gengæld, at en administrator siger ja, én gang når den tilføjes og én gang når den fjernes.

    "Åbn i VS Code" kræver ikke dette: VS Code har selv en linje til den første menu, og Stifinder slår den til.
.PARAMETER Fjern
    Fjerner det hele igen.
.PARAMETER Proev
    Viser, hvad der ville ske, og ændrer ingenting.
.PARAMETER KunByg
    Bygger pakken i målmappen uden at tilføje den til Windows.
#>
[CmdletBinding()]
param(
    [switch]$Fjern,
    [switch]$Proev,
    [switch]$KunByg,
    [string]$Maalmappe
)

. (Join-Path (Split-Path $PSScriptRoot -Parent) 'faelles.ps1')

$Pakkenavn = 'Stifinder.FoersteMenu'

# Asks Windows for an administrator and runs registrer.ps1, which is the only part that needs one.
function Invoke-SomAdministrator([string[]]$Argumenter) {
    $svar = Join-Path $env:TEMP ('stifinder-svar-' + [guid]::NewGuid().ToString('N') + '.txt')
    $sid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
    $linje = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$(Join-Path $PSScriptRoot 'registrer.ps1')`"", '-Sid', $sid, '-Svar', "`"$svar`"") + $Argumenter
    try {
        $proces = Start-Process -FilePath (Join-Path $PSHOME 'powershell.exe') -ArgumentList ($linje -join ' ') -Verb RunAs -WindowStyle Hidden -PassThru -Wait
    }
    catch {
        throw 'Der blev ikke sagt ja til administrator, så intet er ændret.'
    }

    $besked = if (Test-Path -LiteralPath $svar) { [IO.File]::ReadAllText($svar) } else { '' }
    Remove-Item -LiteralPath $svar -Force -ErrorAction SilentlyContinue
    if ($proces.ExitCode -ne 0) { throw "Windows sagde nej. $besked" }
}

# Every build gets a folder of its own, because Windows can hold on to the files in the old one for a while. Only folders
# with our list are looked at.
function Remove-GamleMapper([string]$Undtagen) {
    if (-not (Test-RigtigMappe $Maalmappe)) { return }
    foreach ($gammel in @([IO.Directory]::GetDirectories($Maalmappe) | Where-Object { $_ -ne $Undtagen })) {
        if (-not (Test-RigtigMappe $gammel) -or $null -eq (Read-Filliste $gammel)) { continue }
        try {
            Remove-VoresFiler $gammel
            Show-Rester $gammel
        }
        catch { Write-Obs $_.Exception.Message }
    }

    if (Test-TomMappe $Maalmappe) { [IO.Directory]::Delete($Maalmappe, $false) }
}

$mappe = ''
try {
    Write-Host ''
    Write-Host '  Stifinder: den første højreklikmenu i Windows 11 (ekstra)' -ForegroundColor White
    if ($Proev) { Write-Host '  Prøve: intet bliver ændret.' -ForegroundColor Cyan }
    Write-Host ''

    $Maalmappe = Get-Maalmappe $Maalmappe (Join-Path $env:LOCALAPPDATA 'Programs\Stifinder-menu')
    if (-not $Proev -and -not $KunByg -and (Test-PrivatKopi)) {
        throw 'Dette er startet inde fra et andet program, som har sin egen kopi af Windows'' indstillinger. Dobbeltklik på filen i stedet.'
    }

    if ($Fjern) {
        Invoke-Trin 'fjerne pakken fra Windows (Windows spørger om administrator)' {
            if (Get-AppxPackage -Name $Pakkenavn) { Invoke-SomAdministrator @('-Fjern') }
            Write-Ok 'Pakken er væk'
        }
        Invoke-Trin "fjerne filerne i $Maalmappe" { Remove-GamleMapper '' }
    }
    else {
        if ([Environment]::OSVersion.Version.Build -lt 22000) { throw 'Kun Windows 11 har den første menu. I Windows 10 er der kun én, og der er Stifinder allerede.' }
        if (-not $KunByg) {
            $intelliJ = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Software\Classes\Directory\shell\Stifinder.2.IntelliJ')
            if ($intelliJ) { $intelliJ.Dispose() }
            elseif ($Proev) { Write-Obs 'Stifinder er ikke installeret endnu, eller IntelliJ blev ikke fundet. Det skal være på plads først.' }
            else { throw 'Installér Stifinder først (Installer.cmd). Linjen bruger den almindelige "Åbn i IntelliJ" i højreklikmenuen, og den er her ikke.' }
        }

        $dotnet = Find-Dotnet
        Invoke-Trin 'bygge menulinjen og pakken' {
            $script:mappe = New-EgenMappe (Join-Path $Maalmappe (Get-Date -Format 'yyyyMMdd-HHmmss'))
            $script:pakke = Join-Path $mappe "$Pakkenavn.msix"
            Publish-Projekt $dotnet (Join-Path $PSScriptRoot 'menu\StifinderMenu.csproj') $mappe @()
            Publish-Projekt $dotnet (Join-Path $PSScriptRoot 'pakker\StifinderPakker.csproj') $mappe @()
            & (Join-Path $mappe 'StifinderPakker.exe') pak (Join-Path $PSScriptRoot 'pakke') $pakke
            if ($LASTEXITCODE -ne 0) { throw 'Pakken kunne ikke laves.' }
            Copy-Item -Path (Join-Path $PSScriptRoot 'pakke\*.png') -Destination $mappe
            Write-Filliste $mappe @(Get-NytIndhold $mappe)
            Write-Ok 'Bygget'
        }

        if (-not $KunByg) {
            Write-Trin 'Pakken har ingen signatur, så Windows vil have en administrators ja. Den kan fjernes igen med Fjern-foerste-menu.cmd.'
            if (-not (Read-JaNej 'Skal "Åbn i IntelliJ" i den første menu?' $true)) {
                if ($mappe) {
                    Remove-VoresFiler $mappe
                    if (Test-TomMappe $Maalmappe) { [IO.Directory]::Delete($Maalmappe, $false) }
                }

                Write-Host '  Intet er ændret.'
                exit 0
            }

            Invoke-Trin 'tilføje pakken til Windows (Windows spørger om administrator)' {
                Invoke-SomAdministrator @('-Pakke', "`"$pakke`"", '-Mappe', "`"$mappe`"")
                if (-not (Get-AppxPackage -Name $Pakkenavn)) { throw 'Windows sagde ja, men pakken er der ikke. Den blev måske tilføjet for en anden bruger.' }
                Remove-GamleMapper $mappe
                Write-Ok 'Tilføjet. Kan du ikke se linjen, så log af Windows og på igen.'
            }
        }
    }

    Write-Host ''
    if ($Proev) { Write-Host '  Prøven er slut. Intet er ændret.' -ForegroundColor Cyan }
    else { Write-Host '  Færdig.' -ForegroundColor Green }
    exit 0
}
catch {
    Write-Fejl $_
    if ($mappe -and (Test-RigtigMappe $mappe)) {
        try {
            Write-Filliste $mappe @(Get-NytIndhold $mappe)
            if (-not (Get-AppxPackage -Name $Pakkenavn)) { Remove-VoresFiler $mappe }
        }
        catch { Write-Obs "Der ligger rester i $mappe. Mappen kan slettes." }
    }

    exit 1
}
