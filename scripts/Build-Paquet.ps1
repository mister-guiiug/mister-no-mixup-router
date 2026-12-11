<#
.SYNOPSIS
  Construit dist\mister-no-mixup-router-<version>.zip : ContextLinkRouter.exe, exemple
  de configuration, README et licence ; plus SHA256SUMS.

.PARAMETER Exe
  L'exe a empaqueter (deja compile, eventuellement signe). Sans lui, build.ps1 -Aot.

.EXAMPLE
  .\scripts\Build-Paquet.ps1 -Version 1.0.0 -Exe .\dist\bin\ContextLinkRouter.exe
#>
param(
    [Parameter(Mandatory = $true)][string]$Version,
    [string]$Exe
)
$ErrorActionPreference = 'Stop'
$racine = Split-Path $PSScriptRoot -Parent
$dist = Join-Path $racine 'dist'
$nom = "mister-no-mixup-router-$Version"
$etage = Join-Path $dist $nom

New-Item -ItemType Directory -Force -Path $dist | Out-Null
Get-ChildItem $dist -File | Remove-Item -Force
Remove-Item $etage -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force -Path $etage | Out-Null

if (-not $Exe) {
    $Exe = Join-Path $dist 'bin\ContextLinkRouter.exe'
    & (Join-Path $racine 'build.ps1') -Aot -Out (Split-Path $Exe -Parent) -Version $Version | Out-Null
}
Copy-Item $Exe (Join-Path $etage 'ContextLinkRouter.exe')
foreach ($f in 'contexts.example.json', 'README.md', 'README.fr.md', 'LICENSE') {
    Copy-Item (Join-Path $racine $f) $etage
}

$zip = Join-Path $dist "$nom.zip"
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory($etage, $zip)
Remove-Item $etage -Recurse -Force

$hash = (Get-FileHash $zip -Algorithm SHA256).Hash.ToLower()
[IO.File]::WriteAllText((Join-Path $dist 'SHA256SUMS'), "$hash  $nom.zip`n")
Write-Host "Paquet : $zip"
