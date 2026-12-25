# The list of the files the installation has put in a folder, with a fingerprint (SHA-256) of each. Loaded by faelles.ps1.
#
# It is the only proof that something is ours. A file is removed when it is on the list and still has the content we gave
# it. A folder is removed when it is empty. Links are never followed. Nothing else in the folder is touched, whatever it
# is called, and no folder is ever deleted with its content.
#
# The list is also the diary of an update. While files are being swapped it says which new files are on their way in
# ("ny") and in which folder the old ones wait ("mappe"). Restore-Afbrudt reads that, so an update that was cut short is
# rolled back by the next run, also after a power cut.

$ListeNavn = 'stifinder-filer.txt'
$ListeHoved = '# Stifinder filliste 1'
$ListeForklaring = '# Installationen sletter kun filer, der står her og ikke er ændret. Slet ikke denne fil.'

# $null when there is nothing. The attributes are those of a link itself, not of what it points at.
function Get-Attributter([string]$Sti) {
    try { return [IO.File]::GetAttributes($Sti) }
    catch [IO.FileNotFoundException] { return $null }
    catch [IO.DirectoryNotFoundException] { return $null }
}

function Test-Flag($Attributter, [IO.FileAttributes]$Flag) { return $null -ne $Attributter -and ($Attributter -band $Flag) -eq $Flag }

# A real folder, and not a link to one.
function Test-RigtigMappe([string]$Sti) {
    $attributter = Get-Attributter $Sti
    return (Test-Flag $attributter 'Directory') -and -not (Test-Flag $attributter 'ReparsePoint')
}

function Test-TomMappe([string]$Sti) { return (Test-RigtigMappe $Sti) -and [IO.Directory]::GetFileSystemEntries($Sti).Length -eq 0 }

# A virus scanner often holds a new file for a moment.
function Invoke-Igen([scriptblock]$Handling) {
    for ($forsoeg = 1; ; $forsoeg++) {
        try { return & $Handling }
        catch {
            if ($forsoeg -ge 4) { throw }
            Start-Sleep -Milliseconds 150
        }
    }
}

# The three functions that change something in a folder. The tests cut the power in the middle of them.
function Move-Fil([string]$Fra, [string]$Til) {
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($Til))
    try { Invoke-Igen { [IO.File]::Move($Fra, $Til) } }    # Never overwrites.
    catch { throw "$([IO.Path]::GetFileName($Fra)): $($_.Exception.GetBaseException().Message)" }
}

function Remove-Fil([string]$Sti) {
    Invoke-Igen {
        if (Test-Flag (Get-Attributter $Sti) 'ReadOnly') { [IO.File]::SetAttributes($Sti, 'Normal') }
        [IO.File]::Delete($Sti)
    }
}

# Takes the place of the old list in one step, so there is always a whole one.
function Write-Filliste([string]$Mappe, [object[]]$Filer, [object[]]$Nye = @(), [object[]]$Aendrede = @(), [string]$Gammel = '') {
    $linjer = @($ListeHoved, $ListeForklaring)
    if ($Gammel) { $linjer += "mappe||$Gammel" }
    $linjer += @($Filer | ForEach-Object { "fil|$($_.Aftryk)|$($_.Sti)" })
    $linjer += @($Nye | ForEach-Object { "ny|$($_.Aftryk)|$($_.Sti)" })
    $linjer += @($Aendrede | ForEach-Object { "aendret|$($_.Aftryk)|$($_.Sti)" })
    $indhold = (New-Object Text.UTF8Encoding $false).GetBytes(($linjer -join "`r`n") + "`r`n")

    $liste = Join-Path $Mappe $ListeNavn
    $strøm = [IO.File]::Create("$liste.ny")
    try {
        $strøm.Write($indhold, 0, $indhold.Length)
        $strøm.Flush($true)
    }
    finally { $strøm.Dispose() }

    Invoke-Igen {
        if ([IO.File]::Exists($liste)) { [IO.File]::Replace("$liste.ny", $liste, [NullString]::Value) }
        else { [IO.File]::Move("$liste.ny", $liste) }
    }
}

# $null when the folder has no list, or one that is damaged or points out of the folder.
function Read-Filliste([string]$Mappe) {
    $sti = Join-Path $Mappe $ListeNavn
    $attributter = Get-Attributter $sti
    if ($null -eq $attributter -or (Test-Flag $attributter 'Directory') -or (Test-Flag $attributter 'ReparsePoint')) { return $null }

    $linjer = @([IO.File]::ReadAllLines($sti))
    if ($linjer.Count -eq 0 -or $linjer[0] -ne $ListeHoved) { return $null }

    $liste = [pscustomobject]@{ Filer = @(); Nye = @(); Aendrede = @(); Gammel = '' }
    # Windows drops a dot or a space at the end of a name, so such a name would mean another file than it says.
    $led = '(?!\.{1,2}(\\|$))[^\\/:*?"<>|\x00-\x1f]*[^\\/:*?"<>|\x00-\x1f. ]'
    foreach ($linje in $linjer | Where-Object { $_ -and -not $_.StartsWith('#') }) {
        if ($linje -match "^mappe\|\|($led)$") { $liste.Gammel = $Matches[1] }
        elseif ($linje -match "^(?<slags>fil|ny|aendret)\|(?<aftryk>[0-9A-F]{64})\|(?<sti>$led(\\$led)*)$") {
            $fil = [pscustomobject]@{ Sti = $Matches['sti']; Aftryk = $Matches['aftryk'] }
            switch ($Matches['slags']) {
                'fil' { $liste.Filer += $fil }
                'ny' { $liste.Nye += $fil }
                'aendret' { $liste.Aendrede += $fil }
            }
        }
        else { return $null }
    }

    return $liste
}

function Get-Aftryk([string]$Fil) {
    $sha = [Security.Cryptography.SHA256]::Create()
    $strøm = [IO.File]::Open($Fil, 'Open', 'Read', 'ReadWrite, Delete')
    try { return [BitConverter]::ToString($sha.ComputeHash($strøm)).Replace('-', '') }
    finally {
        $strøm.Dispose()
        $sha.Dispose()
    }
}

# What lies at the path right now: a fingerprint, 'mangler' (nothing), or 'andet' (a folder, or a link on the way).
function Get-Nu([string]$Mappe, [string]$Sti) {
    $her = $Mappe
    $dele = $Sti.Split('\')
    for ($nummer = 1; $nummer -le $dele.Length; $nummer++) {
        $her = Join-Path $her $dele[$nummer - 1]
        $attributter = Get-Attributter $her
        if ($null -eq $attributter) { return 'mangler' }
        if (Test-Flag $attributter 'ReparsePoint') { return 'andet' }
        if ((Test-Flag $attributter 'Directory') -eq ($nummer -eq $dele.Length)) { return 'andet' }
    }

    return Get-Aftryk $her
}

# Every step of the path is a real folder, so it does not lead out through a link.
function Test-RigtigVej([string]$Mappe, [string]$Sti) {
    $her = $Mappe
    foreach ($del in $Sti.Split('\')) {
        $her = Join-Path $her $del
        if (-not (Test-RigtigMappe $her)) { return $false }
    }

    return $true
}

# Everything in the folder, as relative paths. A link is on the list itself, but not what is behind it. An empty folder
# ends with a backslash.
function Get-Indhold([string]$Mappe, [string]$Foran = '') {
    foreach ($ting in [IO.Directory]::GetFileSystemEntries($Mappe)) {
        $navn = $Foran + [IO.Path]::GetFileName($ting)
        if (-not (Test-RigtigMappe $ting)) { $navn }
        elseif (Test-TomMappe $ting) { "$navn\" }
        else { Get-Indhold $ting "$navn\" }
    }
}

# The files in a folder this run has made and filled itself. They are also written all the way to the disk, because the
# old version is removed right after.
function Get-NytIndhold([string]$Mappe) {
    foreach ($sti in @(Get-Indhold $Mappe | Where-Object { -not $_.EndsWith('\') -and $_ -ne $ListeNavn })) {
        $fil = Join-Path $Mappe $sti
        $adgang = if (Test-Flag (Get-Attributter $fil) 'ReadOnly') { 'Read' } else { 'ReadWrite' }
        $strøm = [IO.File]::Open($fil, 'Open', $adgang, 'Read')
        try { $strøm.Flush($true) } finally { $strøm.Dispose() }
        [pscustomobject]@{ Sti = $sti; Aftryk = Get-Aftryk $fil }
    }
}

# A folder that was not there before. When the name is taken, the next free one is used.
function New-EgenMappe([string]$Oenske) {
    $sti = $Oenske
    for ($nummer = 2; $null -ne (Get-Attributter $sti); $nummer++) { $sti = "$Oenske-$nummer" }
    [void](New-Item -ItemType Directory -Path $sti)
    return $sti
}

# Our program may be put here: nothing is there, or the folder is empty, or it has our list.
function Test-VoresMappe([string]$Mappe) {
    $attributter = Get-Attributter $Mappe
    if ($null -eq $attributter) { return $true }
    if (-not (Test-RigtigMappe $Mappe)) { return $false }
    return (Test-TomMappe $Mappe) -or $null -ne (Read-Filliste $Mappe)
}

function Get-Afvisning([string]$Mappe) {
    if (-not (Test-RigtigMappe $Mappe)) { return "$Mappe er en fil eller en genvej til et andet sted, og ikke en almindelig mappe. Den er ikke rørt." }
    $eksempel = @(Get-Indhold $Mappe | Select-Object -First 3) -join ', '
    return "Mappen $Mappe er ikke rørt. Der ligger noget i den ($eksempel), men ikke Stifinders filliste ($ListeNavn), så det kan være dit eget."
}

# Removes the folders the files lay in, from the inside and out, when nothing is left in them.
function Remove-TommeMapper([string]$Mappe, [object[]]$Filer) {
    $mapper = foreach ($fil in $Filer) {
        $over = [IO.Path]::GetDirectoryName($fil.Sti)
        while ($over) {
            $over
            $over = [IO.Path]::GetDirectoryName($over)
        }
    }
    foreach ($under in @($mapper | Select-Object -Unique | Sort-Object Length -Descending)) {
        $sti = Join-Path $Mappe $under
        if ((Test-RigtigVej $Mappe $under) -and (Test-TomMappe $sti)) { [IO.Directory]::Delete($sti, $false) }
    }
}

# Removes our own files, then our list, then the folders that are empty. Everything else stays.
function Remove-VoresFiler([string]$Mappe) {
    $liste = Read-Filliste $Mappe
    if ($null -eq $liste) { throw (Get-Afvisning $Mappe) }

    $iBrug = @()
    foreach ($fil in $liste.Filer) {
        try {
            if ((Get-Nu $Mappe $fil.Sti) -eq $fil.Aftryk) { Remove-Fil (Join-Path $Mappe $fil.Sti) }
        }
        catch { $iBrug += $fil }
    }
    if ($iBrug.Count -gt 0) {
        Write-Filliste $Mappe $iBrug
        throw "$($iBrug.Count) af Stifinders filer i $Mappe er i brug og kunne ikke slettes ($($iBrug[0].Sti)). Luk det program, der bruger dem, og prøv igen."
    }

    Remove-Fil (Join-Path $Mappe "$ListeNavn.ny")
    Remove-Fil (Join-Path $Mappe $ListeNavn)
    Remove-TommeMapper $Mappe $liste.Filer
    if (Test-TomMappe $Mappe) { [IO.Directory]::Delete($Mappe, $false) }
}

# Tells what is left in the folder that we did not put there.
function Show-Rester([string]$Mappe) {
    if (-not (Test-RigtigMappe $Mappe)) { return }
    $liste = Read-Filliste $Mappe
    $vores = @{ $ListeNavn = $true }
    if ($null -ne $liste) { foreach ($fil in $liste.Filer) { $vores[$fil.Sti] = $true } }
    try { $rester = @(Get-Indhold $Mappe | Where-Object { -not $vores.ContainsKey($_) }) }
    catch {
        Write-Obs "Der ligger også noget i $Mappe, som Windows ikke giver lov til at se. Det er ikke rørt."
        return
    }
    if ($rester.Count -eq 0) { return }

    Write-Obs "Dette i $Mappe er ikke Stifinders, eller det er ændret siden. Det er ikke rørt:"
    $rester | Select-Object -First 12 | ForEach-Object { Write-Trin "    $_" }
    if ($rester.Count -gt 12) { Write-Trin "    ... og $($rester.Count - 12) mere" }
}

# The old files that wait in <folder>.gammel. A file the user had changed goes back beside the new one, the rest is ours.
function Clear-Gammel([string]$Gammel, [string]$Maal) {
    $liste = Read-Filliste $Gammel
    foreach ($fil in $liste.Aendrede) {
        if ((Get-Nu $Gammel $fil.Sti) -eq 'mangler' -or -not (Test-RigtigMappe $Maal)) { continue }
        $navn = "$($fil.Sti).aendret"
        for ($nummer = 2; $nummer -lt 100 -and (Get-Nu $Maal $navn) -ne 'mangler'; $nummer++) { $navn = "$($fil.Sti).aendret-$nummer" }
        if ((Get-Nu $Maal $navn) -ne 'mangler') { continue }    # The folder it lay in is a link now. Then it stays here.
        Move-Fil (Join-Path $Gammel $fil.Sti) (Join-Path $Maal $navn)
        Write-Obs "$($fil.Sti) var ændret, siden Stifinder lagde den der. Den ændrede udgave er gemt som $navn"
    }

    Remove-VoresFiler $Gammel
    if (Test-RigtigMappe $Gammel) { Remove-TommeMapper $Gammel $liste.Aendrede }
    if (Test-TomMappe $Gammel) { [IO.Directory]::Delete($Gammel, $false) }
}

# Puts the old version back when an update was cut short. Does nothing when there was none.
function Restore-Afbrudt([string]$Maal) {
    if (-not (Test-RigtigMappe $Maal)) { return }
    $liste = Read-Filliste $Maal
    if ($null -eq $liste -or ($liste.Nye.Count -eq 0 -and -not $liste.Gammel)) { return }

    Write-Trin 'En opdatering blev ikke færdig. Den gamle version lægges tilbage ...'
    foreach ($fil in $liste.Nye) {
        if ((Get-Nu $Maal $fil.Sti) -eq $fil.Aftryk) { Remove-Fil (Join-Path $Maal $fil.Sti) }
    }

    $gammel = if ($liste.Gammel) { Join-Path ([IO.Path]::GetDirectoryName($Maal)) $liste.Gammel } else { '' }
    $venter = if ($gammel -and (Test-RigtigMappe $gammel)) { Read-Filliste $gammel } else { $null }
    if ($null -ne $venter) {
        foreach ($fil in $venter.Filer + $venter.Aendrede) {
            if ((Get-Nu $gammel $fil.Sti) -eq 'mangler') { continue }
            if ((Get-Nu $Maal $fil.Sti) -ne 'mangler') { throw "Den gamle version kan ikke lægges tilbage, for der ligger noget andet som $($fil.Sti) i $Maal. Flyt det, og prøv igen. Stifinders gamle filer ligger i $gammel" }
            Move-Fil (Join-Path $gammel $fil.Sti) (Join-Path $Maal $fil.Sti)
        }
    }

    Remove-TommeMapper $Maal $liste.Nye
    if ($liste.Filer.Count -gt 0) { Write-Filliste $Maal $liste.Filer }
    else {
        Write-Filliste $Maal @()
        Remove-VoresFiler $Maal
    }
    if ($null -ne $venter) { Clear-Gammel $gammel $Maal }
}

# Puts a folder in order before it is used: an update that was cut short is rolled back, and what it left beside the
# folder is removed. A folder with such a name but without our list belongs to somebody else.
function Repair-Installation([string]$Maal) {
    Restore-Afbrudt $Maal
    $over = [IO.Path]::GetDirectoryName($Maal)
    if (-not [IO.Directory]::Exists($over)) { return }
    $navne = '^' + [regex]::Escape([IO.Path]::GetFileName($Maal)) + '\.(ny|gammel)(-\d+)?$'
    foreach ($mappe in @([IO.Directory]::GetDirectories($over) | Where-Object { [IO.Path]::GetFileName($_) -match $navne })) {
        try {
            if ((Test-RigtigMappe $mappe) -and $null -ne (Read-Filliste $mappe)) { Clear-Gammel $mappe $Maal }
        }
        catch { Write-Obs $_.Exception.Message }
        if ($null -ne (Get-Attributter $mappe)) { Write-Obs "Mappen $mappe er ikke rørt, for den eller noget i den er ikke Stifinders." }
    }
}

# Swaps the files of the old version for those of the new. Everything that can stop it is looked at first. If something
# goes wrong on the way, the old version is put back.
function Switch-Mappe([string]$Ny, [string]$Maal) {
    if (-not (Test-VoresMappe $Maal)) { throw (Get-Afvisning $Maal) }
    Restore-Afbrudt $Maal

    $nye = @(Get-NytIndhold $Ny)
    Write-Filliste $Ny $nye
    $liste = Read-Filliste $Maal
    $gamle = @(if ($null -ne $liste) { $liste.Filer })
    $kendte = @{}
    foreach ($fil in $gamle) { $kendte[$fil.Sti] = $fil.Aftryk }

    $ud = @()
    $ind = @()
    $aendrede = @()
    $kommer = @{}
    foreach ($fil in $nye) {
        $kommer[$fil.Sti] = $true
        $nu = Get-Nu $Maal $fil.Sti
        if ($nu -eq 'andet' -or ($nu -ne 'mangler' -and -not $kendte.ContainsKey($fil.Sti))) {
            throw "$($fil.Sti) i $Maal er ikke Stifinders, men den nye version skal bruge pladsen. Flyt den, og prøv igen. Intet er ændret."
        }

        if ($nu -eq $fil.Aftryk) { continue }    # The same in both versions.
        $ind += $fil
        if ($nu -eq 'mangler') { continue }
        $laa = [pscustomobject]@{ Sti = $fil.Sti; Aftryk = $nu }
        if ($nu -eq $kendte[$fil.Sti]) { $ud += $laa } else { $aendrede += $laa }
    }
    $ud += @($gamle | Where-Object { -not $kommer.ContainsKey($_.Sti) -and (Get-Nu $Maal $_.Sti) -eq $_.Aftryk })

    $gammel = ''
    if ($ud.Count + $aendrede.Count -gt 0) {
        $gammel = New-EgenMappe "$Maal.gammel"
        Write-Filliste $gammel $ud -Aendrede $aendrede
    }

    [void][IO.Directory]::CreateDirectory($Maal)
    $paaPlads = $false
    $grund = ''
    $ogsaa = ''
    try {
        Write-Filliste $Maal $gamle -Nye $ind -Gammel ([IO.Path]::GetFileName($gammel))
        foreach ($fil in $ud + $aendrede) { Move-Fil (Join-Path $Maal $fil.Sti) (Join-Path $gammel $fil.Sti) }
        foreach ($fil in $ind) { Move-Fil (Join-Path $Ny $fil.Sti) (Join-Path $Maal $fil.Sti) }
        Write-Filliste $Maal $nye
        $paaPlads = $true
    }
    catch { $grund = $_.Exception.Message }
    finally {
        # Not in the catch block, which is skipped when the user presses Ctrl+C.
        if (-not $paaPlads) {
            try { Restore-Afbrudt $Maal } catch { $ogsaa = $_.Exception.Message }
        }
    }
    if ($ogsaa) { throw "Opdateringen gik i stå ($grund), og den gamle version kunne ikke lægges helt tilbage: $ogsaa Intet er slettet. Genstart computeren, og kør Installer.cmd igen, så bliver det rettet." }
    if ($grund) { throw "Filerne kunne ikke skiftes ud, så det er stadig den gamle version, der ligger der. $grund" }

    # The new version is in place. What is left to do can wait for the next run if a file is in use.
    try {
        Remove-TommeMapper $Maal $gamle
        if ($gammel) { Clear-Gammel $gammel $Maal }
        Remove-VoresFiler $Ny
    }
    catch { Write-Obs "Den nye version er på plads, men der er rester af den gamle: $($_.Exception.Message)" }
    Show-Rester $Maal
}

# The whole uninstallation of the files.
function Remove-Program([string]$Maal) {
    if (-not (Test-VoresMappe $Maal)) { throw (Get-Afvisning $Maal) }
    Repair-Installation $Maal
    if ($null -eq (Read-Filliste $Maal)) { return }
    Remove-VoresFiler $Maal
    Show-Rester $Maal
}

# The index, the settings, the key and the diaries of the tidying. There is no list of them, since the program makes them
# as it goes, so only the names it uses are removed.
function Remove-Data([string]$Mappe) {
    if (-not (Test-RigtigMappe $Mappe)) { throw "$Mappe er en genvej til et andet sted. Den er ikke rørt." }
    $navne = '^(proeve\\)?(indeks\.db|indstillinger\.json|noegle\.bin|vindue\.json|log\.txt)([.-][^\\]+)?$|^oprydninger\\[^\\]+\.jsonl$'
    if (@('indeks.db', 'indstillinger.json', 'noegle.bin', 'vindue.json' | Where-Object { [IO.File]::Exists((Join-Path $Mappe $_)) }).Count -eq 0) {
        throw "Mappen $Mappe ligner ikke Stifinders. Den er ikke rørt."
    }

    $egne = @(Get-Indhold $Mappe | Where-Object { $_ -match $navne } | ForEach-Object { [pscustomobject]@{ Sti = $_ } })
    foreach ($fil in $egne) { Remove-Fil (Join-Path $Mappe $fil.Sti) }
    Remove-TommeMapper $Mappe ($egne + [pscustomobject]@{ Sti = 'oprydninger\x' })
    if (Test-TomMappe $Mappe) { [IO.Directory]::Delete($Mappe, $false) }
    Show-Rester $Mappe
}
