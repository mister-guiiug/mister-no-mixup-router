<#
.SYNOPSIS
  Declare ContextLinkRouter comme navigateur web aupres de Windows (HKCU, sans droits admin),
  puis ouvre les Applications par defaut pour le choisir.

.DESCRIPTION
  Windows 10 ne laisse aucun programme se mettre navigateur par defaut tout seul :
  le choix final se fait dans Parametres > Applications par defaut > Navigateur web.
  Pour revenir en arriere : Unregister-ContextLinkRouter.ps1.
#>
$ErrorActionPreference = 'Stop'
$exe  = Join-Path $PSScriptRoot 'ContextLinkRouter.exe'
if (-not (Test-Path $exe)) { throw "Introuvable : $exe (lancer build.ps1)" }
# Icone : un claude.ico pose a cote de l'exe s'il existe, sinon celle de l'exe.
$icon = Join-Path $PSScriptRoot 'claude.ico'
if (-not (Test-Path $icon)) { $icon = $exe }
$cmd  = "`"$exe`" `"%1`""

function Set-Key($path, $values) {
    if (-not (Test-Path $path)) { New-Item -Path $path -Force | Out-Null }
    foreach ($k in $values.Keys) {
        if ($k -eq '(default)') { Set-Item -Path $path -Value $values[$k] }
        else { New-ItemProperty -Path $path -Name $k -Value $values[$k] -PropertyType String -Force | Out-Null }
    }
}

# ProgIDs : liens web et fichiers HTML
Set-Key 'HKCU:\Software\Classes\ContextLinkRouterURL' @{ '(default)' = 'ContextLinkRouter URL'; 'URL Protocol' = ''; 'FriendlyTypeName' = 'ContextLinkRouter URL' }
Set-Key 'HKCU:\Software\Classes\ContextLinkRouterURL\DefaultIcon' @{ '(default)' = "$icon,0" }
Set-Key 'HKCU:\Software\Classes\ContextLinkRouterURL\shell\open\command' @{ '(default)' = $cmd }
Set-Key 'HKCU:\Software\Classes\ContextLinkRouterHTML' @{ '(default)' = 'ContextLinkRouter HTML' }
Set-Key 'HKCU:\Software\Classes\ContextLinkRouterHTML\DefaultIcon' @{ '(default)' = "$icon,0" }
Set-Key 'HKCU:\Software\Classes\ContextLinkRouterHTML\shell\open\command' @{ '(default)' = $cmd }

# Declaration "navigateur"
$client = 'HKCU:\Software\Clients\StartMenuInternet\ContextLinkRouter'
Set-Key $client @{ '(default)' = 'ContextLinkRouter' }
Set-Key "$client\DefaultIcon" @{ '(default)' = "$icon,0" }
Set-Key "$client\shell\open\command" @{ '(default)' = "`"$exe`"" }
Set-Key "$client\Capabilities" @{
    'ApplicationName'        = 'ContextLinkRouter'
    'ApplicationDescription' = 'Ouvre les liens des contextes Claude dans le bon conteneur Firefox'
    'ApplicationIcon'        = "$icon,0"
}
Set-Key "$client\Capabilities\URLAssociations" @{ 'http' = 'ContextLinkRouterURL'; 'https' = 'ContextLinkRouterURL' }
Set-Key "$client\Capabilities\FileAssociations" @{ '.htm' = 'ContextLinkRouterHTML'; '.html' = 'ContextLinkRouterHTML' }
Set-Key "$client\Capabilities\StartMenu" @{ 'StartMenuInternet' = 'ContextLinkRouter' }
Set-Key 'HKCU:\Software\RegisteredApplications' @{ 'ContextLinkRouter' = 'Software\Clients\StartMenuInternet\ContextLinkRouter\Capabilities' }

Write-Host "ContextLinkRouter est declare comme navigateur."
Write-Host "Dans la fenetre qui s'ouvre : Navigateur web > ContextLinkRouter."
Start-Process 'ms-settings:defaultapps'
