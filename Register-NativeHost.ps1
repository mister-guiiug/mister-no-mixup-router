<#
.SYNOPSIS
  Declare ContextLinkRouter.exe comme hote native messaging "claude_contexts" pour Firefox
  (HKCU, sans droits admin). Seule l'extension No Mix-up (mister-no-mixup@mister-guiiug)
  peut l'appeler.

.DESCRIPTION
  Ecrit le manifeste native-host\claude_contexts.json a cote de l'exe, puis la cle
  HKCU\Software\Mozilla\NativeMessagingHosts\claude_contexts qui pointe dessus.
  A relancer si le dossier de l'exe change. Pour retirer : Unregister-ContextLinkRouter.ps1.
#>
$ErrorActionPreference = 'Stop'
$exe      = Join-Path $PSScriptRoot 'ContextLinkRouter.exe'
$dir      = Join-Path $PSScriptRoot 'native-host'
$manifest = Join-Path $dir 'claude_contexts.json'
if (-not (Test-Path $exe)) { throw "Introuvable : $exe (lancer build.ps1)" }

New-Item -ItemType Directory -Force -Path $dir | Out-Null
$json = [ordered]@{
    name               = 'claude_contexts'
    description        = 'ContextLinkRouter : contextes Claude et verification des liens signes'
    path               = $exe
    type               = 'stdio'
    allowed_extensions = @('mister-no-mixup@mister-guiiug')
} | ConvertTo-Json
[System.IO.File]::WriteAllText($manifest, $json, (New-Object System.Text.UTF8Encoding $false))

$key = 'HKCU:\Software\Mozilla\NativeMessagingHosts\claude_contexts'
if (-not (Test-Path $key)) { New-Item -Path $key -Force | Out-Null }
Set-Item -Path $key -Value $manifest
Write-Host "Hote native messaging declare : $manifest"
