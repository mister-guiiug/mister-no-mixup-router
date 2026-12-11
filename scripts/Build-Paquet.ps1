<#
.SYNOPSIS
  Construit dist\mister-no-mixup-router-<version>.zip : ContextLinkRouter.exe compile,
  scripts d'enregistrement, exemple de configuration, README et licence ; plus SHA256SUMS.

.EXAMPLE
  .\scripts\Build-Paquet.ps1 -Version 1.0.0
#>
param([Parameter(Mandatory = $true)][string]$Version)
$ErrorActionPreference = 'Stop'
$racine = Split-Path $PSScriptRoot -Parent
$dist = Join-Path $racine 'dist'
$nom = "mister-no-mixup-router-$Version"
$etage = Join-Path $dist $nom

Remove-Item $dist -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force -Path $etage | Out-Null
& (Join-Path $racine 'build.ps1') -Out (Join-Path $etage 'ContextLinkRouter.exe') | Out-Null
foreach ($f in 'Register-ContextLinkRouter.ps1', 'Unregister-ContextLinkRouter.ps1', 'Register-NativeHost.ps1',
               'contexts.example.json', 'README.md', 'README.fr.md', 'LICENSE') {
    Copy-Item (Join-Path $racine $f) $etage
}

$zip = Join-Path $dist "$nom.zip"
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory($etage, $zip)
Remove-Item $etage -Recurse -Force

$lignes = Get-ChildItem $dist -File | ForEach-Object {
    "$((Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLower())  $($_.Name)"
}
[IO.File]::WriteAllText((Join-Path $dist 'SHA256SUMS'), (($lignes -join "`n") + "`n"))
Write-Host "Paquet : $zip"
