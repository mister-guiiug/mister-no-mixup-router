<#
.SYNOPSIS
  Retire ContextLinkRouter des navigateurs Windows et rouvre les Applications par defaut
  pour remettre Firefox.
#>
$keys = @(
    'HKCU:\Software\Clients\StartMenuInternet\ContextLinkRouter',
    'HKCU:\Software\Classes\ContextLinkRouterURL',
    'HKCU:\Software\Classes\ContextLinkRouterHTML',
    'HKCU:\Software\Mozilla\NativeMessagingHosts\claude_contexts'
)
foreach ($k in $keys) { if (Test-Path $k) { Remove-Item $k -Recurse -Force } }
Remove-ItemProperty 'HKCU:\Software\RegisteredApplications' -Name 'ContextLinkRouter' -ErrorAction SilentlyContinue
Write-Host "ContextLinkRouter retire. Dans la fenetre qui s'ouvre : Navigateur web > Firefox."
Start-Process 'ms-settings:defaultapps'
