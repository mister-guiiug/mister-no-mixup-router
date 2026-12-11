<#
.SYNOPSIS
  Compile ContextLinkRouter.exe avec le SDK .NET (global.json).

.DESCRIPTION
  -Aot : un seul exe natif (NativeAOT), sans runtime .NET a installer ; demande les
         outils C++ de Visual Studio (presents sur les runneurs GitHub Windows).
  Sans -Aot : un exe classique et sa dll, pour tester en local ; il lui faut le
         runtime .NET 10.
  Le SDK est cherche dans le PATH, puis dans %USERPROFILE%\.dotnet.

.EXAMPLE
  .\build.ps1 -Out .\bin\dev
  .\build.ps1 -Aot -Out .\dist\bin -Version 1.2.0
#>
param(
    [string]$Out = (Join-Path $PSScriptRoot 'bin\dev'),
    [switch]$Aot,
    [string]$Version = '',
    [string]$Runtime = 'win-x64'
)
$ErrorActionPreference = 'Stop'
$env:DOTNET_NOLOGO = '1'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'

$dotnet = (Get-Command dotnet -ErrorAction SilentlyContinue).Source
if (-not $dotnet -or -not (& $dotnet --list-sdks)) { $dotnet = Join-Path $env:USERPROFILE '.dotnet\dotnet.exe' }
if (-not (Test-Path $dotnet)) { throw "SDK .NET introuvable (dotnet)" }

$publishArgs = @('publish', (Join-Path $PSScriptRoot 'src\ContextLinkRouter.csproj'),
                 '-c', 'Release', '-r', $Runtime, '-o', $Out, '--nologo', '-v', 'quiet',
                 "-p:PublishAot=$(if ($Aot) { 'true' } else { 'false' })", '-p:SelfContained=false')
if ($Aot) { $publishArgs[-1] = '-p:SelfContained=true' }
if ($Version) { $publishArgs += "-p:Version=$Version" }

& $dotnet @publishArgs
if ($LASTEXITCODE -ne 0) { throw "Echec de la compilation (dotnet $LASTEXITCODE)" }
Write-Host "Compile$(if ($Aot) { ' (NativeAOT)' }) : $(Join-Path $Out 'ContextLinkRouter.exe')"
