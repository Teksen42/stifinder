# The part of foerste-menu.ps1 that runs as administrator. It adds or removes one package and does nothing else.
param(
    [Parameter(Mandatory)][string]$Sid,
    [Parameter(Mandatory)][string]$Svar,
    [string]$Pakke,
    [string]$Mappe,
    [switch]$Fjern
)

$ErrorActionPreference = 'Stop'
try {
    # A user without administrator rights is asked for somebody else's password, and that person would get the menu.
    if ([Security.Principal.WindowsIdentity]::GetCurrent().User.Value -ne $Sid) {
        throw 'Der blev logget ind som en anden bruger. Det virker kun, når du selv er administrator på computeren.'
    }

    # Windows refuses the same version with new content, so the old one goes first.
    Get-AppxPackage -AllUsers -Name 'Stifinder.FoersteMenu' | Remove-AppxPackage -AllUsers
    if (-not $Fjern) { Add-AppxPackage -Path $Pakke -ExternalLocation $Mappe -AllowUnsigned }
    exit 0
}
catch {
    [IO.File]::WriteAllText($Svar, $_.Exception.Message)
    exit 1
}
