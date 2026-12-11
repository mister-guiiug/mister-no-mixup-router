<#
.SYNOPSIS
  Compile ContextLinkRouter.exe avec le csc du .NET Framework 4.x livre avec Windows :
  ni SDK, ni Visual Studio, ni droits admin.

.EXAMPLE
  .\build.ps1
  .\build.ps1 -Out C:\ClaudeContexts\ContextLinkRouter.exe
#>
param([string]$Out = (Join-Path $PSScriptRoot 'ContextLinkRouter.exe'))
$ErrorActionPreference = 'Stop'

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
if (-not (Test-Path $csc)) { throw ".NET Framework 4.x introuvable (csc.exe)" }

$cscArgs = @('/nologo', '/target:winexe', '/optimize+',
             '/r:System.Web.Extensions.dll', '/r:System.Management.dll', "/out:$Out")
$icon = Join-Path $PSScriptRoot 'assets\router.ico'
if (Test-Path $icon) { $cscArgs += "/win32icon:$icon" }
$cscArgs += (Join-Path $PSScriptRoot 'src\ContextLinkRouter.cs')

& $csc @cscArgs
if ($LASTEXITCODE -ne 0) { throw "Echec de la compilation (csc $LASTEXITCODE)" }
Write-Host "Compile : $Out"
