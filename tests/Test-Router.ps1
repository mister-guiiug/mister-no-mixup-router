<#
.SYNOPSIS
  Tests de ContextLinkRouter.exe, en boite noire : hote native messaging, liens signes,
  contexte reconnu par l'environnement, liens claude://, cle DPAPI, --install, --status,
  --uninstall. Tout se passe dans un dossier temporaire et sous une cle de registre de
  test (NOMIXUP_TEST_REGISTRY) : rien n'est touche sur la machine.

.PARAMETER Exe
  L'exe a tester (par exemple la sortie NativeAOT de la CI). Sans lui, build.ps1
  compile un exe classique dans le dossier temporaire.

.EXAMPLE
  .\tests\Test-Router.ps1
  .\tests\Test-Router.ps1 -Exe .\dist\bin\ContextLinkRouter.exe
#>
param([string]$Exe)
$ErrorActionPreference = 'Stop'
$racine = Split-Path $PSScriptRoot -Parent
$tmp = Join-Path ([IO.Path]::GetTempPath()) ("clr-tests-" + [guid]::NewGuid().ToString('N'))
$portable = Join-Path $tmp 'portable'      # exe + contexts.json : mode portable
$installe = Join-Path $tmp 'installe'      # exe seul : configuration dans LOCALAPPDATA
$local = Join-Path $tmp 'local'
$roaming = Join-Path $tmp 'roaming'
$regTest = 'Software\NoMixupTests\' + [guid]::NewGuid().ToString('N')
$script:echecs = 0
$script:total = 0
Add-Type -AssemblyName System.Security

function Test-Cas([string]$nom, [scriptblock]$corps) {
    $script:total++
    try { & $corps; Write-Host "ok   $nom" }
    catch { $script:echecs++; Write-Host "ECHEC $nom : $($_.Exception.Message)" }
}
function Assert-Egal($attendu, $obtenu, [string]$quoi) {
    if ("$attendu" -ne "$obtenu") { throw "$quoi : attendu '$attendu', obtenu '$obtenu'" }
}
function Assert-Contient([string]$texte, [string]$motif, [string]$quoi) {
    if (-not $texte.Contains($motif)) { throw "$quoi : '$motif' absent de :`n$texte" }
}

# Un environnement maitrise : ni le CLAUDE_CONFIG_DIR ni le NOMIXUP_HOME de la session.
function New-Psi([string]$exe, [string]$arguments, [hashtable]$envVars) {
    $psi = New-Object Diagnostics.ProcessStartInfo $exe
    $psi.Arguments = $arguments
    $psi.UseShellExecute = $false
    $psi.RedirectStandardOutput = $true
    foreach ($n in 'CLAUDE_CONFIG_DIR', 'NOMIXUP_HOME', 'CONTEXT_ROUTER_DRYRUN', 'NOMIXUP_TEST_REGISTRY') { $psi.EnvironmentVariables.Remove($n) }
    if ($envVars) { foreach ($k in $envVars.Keys) { $psi.EnvironmentVariables[$k] = $envVars[$k] } }
    return $psi
}

# Lance le routeur, rend son code de sortie et ce qu'il a ecrit.
function Invoke-Routeur([string]$exe, [string]$arguments, [hashtable]$envVars) {
    $p = [Diagnostics.Process]::Start((New-Psi $exe $arguments $envVars))
    $sortie = $p.StandardOutput.ReadToEnd()
    if (-not $p.WaitForExit(30000)) { $p.Kill(); throw "routeur bloque" }
    return [pscustomobject]@{ Code = $p.ExitCode; Sortie = $sortie }
}
function Invoke-Lien([string]$lien, [hashtable]$envVars = @{}) {
    $envVars['CONTEXT_ROUTER_DRYRUN'] = '1'
    $r = Invoke-Routeur $script:exePortable "`"$lien`"" $envVars
    $fichier = "$portable\state\dryrun-last.txt"
    $texte = if (Test-Path $fichier) { [IO.File]::ReadAllText($fichier) } else { '' }
    return [pscustomobject]@{ Code = $r.Code; Action = $texte }
}

# Sans cela, Process ecrit un BOM UTF-8 en tete de l'entree standard redirigee
# (encodage de la console, ecrit des le demarrage) : la longueur lue serait fausse.
[Console]::InputEncoding = New-Object Text.UTF8Encoding $false

# Un message au format native messaging (longueur sur 4 octets + JSON UTF-8), une reponse.
function Send-Natif([byte[]]$octets) {
    $psi = New-Psi $script:exePortable "`"$portable\native-host\claude_contexts.json`" mister-no-mixup@mister-guiiug" @{}
    $psi.RedirectStandardInput = $true
    $p = [Diagnostics.Process]::Start($psi)
    $p.StandardInput.BaseStream.Write($octets, 0, $octets.Length)
    $p.StandardInput.Close()
    $sortie = New-Object IO.MemoryStream
    $p.StandardOutput.BaseStream.CopyTo($sortie)
    if (-not $p.WaitForExit(15000)) { $p.Kill(); throw "hote natif bloque" }
    $b = $sortie.ToArray()
    if ($b.Length -lt 4) { throw "reponse vide" }
    $n = [BitConverter]::ToInt32($b, 0)
    return ([Text.Encoding]::UTF8.GetString($b, 4, $n) | ConvertFrom-Json)
}
function Invoke-Natif($message) {
    $corps = [Text.Encoding]::UTF8.GetBytes(($message | ConvertTo-Json -Compress))
    return Send-Natif ([BitConverter]::GetBytes([int]$corps.Length) + $corps)
}

$entropie = [Text.Encoding]::UTF8.GetBytes('mister-no-mixup-router')
function Get-Cle {
    $octets = [IO.File]::ReadAllBytes("$portable\state\router.key")
    if ($octets.Length -eq 32) { return , $octets }
    return , [Security.Cryptography.ProtectedData]::Unprotect($octets, $entropie, 'CurrentUser')
}
function Get-Signature([string]$conteneur, [string]$url, [string]$ts, [byte[]]$cle = (Get-Cle)) {
    $h = New-Object Security.Cryptography.HMACSHA256 (, $cle)
    $mac = $h.ComputeHash([Text.Encoding]::UTF8.GetBytes("$conteneur`n$url`n$ts"))
    return (($mac | ForEach-Object { $_.ToString('x2') }) -join '')
}
function Get-Maintenant { [DateTimeOffset]::UtcNow.ToUnixTimeSeconds().ToString() }
function Test-AclProprietaire([string]$fichier) {
    $acl = Get-Acl $fichier
    $regles = @($acl.Access)
    return $acl.AreAccessRulesProtected -and $regles.Count -eq 1 -and
        $regles[0].IdentityReference.Translate([Security.Principal.SecurityIdentifier]).Value -eq
        [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
}

try {
    New-Item -ItemType Directory -Force -Path $portable, $installe, $local, $roaming | Out-Null
    if ($Exe) { $source = Split-Path (Resolve-Path $Exe) -Parent }
    else {
        $source = Join-Path $tmp 'build'
        & (Join-Path $racine 'build.ps1') -Out $source | Out-Null
        # Exe classique : runtime .NET 10 du SDK de l'utilisateur s'il n'y en a pas d'autre.
        if (Test-Path "$env:USERPROFILE\.dotnet\dotnet.exe") { $env:DOTNET_ROOT = "$env:USERPROFILE\.dotnet" }
    }
    Copy-Item "$source\ContextLinkRouter*" $portable
    Copy-Item "$source\ContextLinkRouter*" $installe
    $script:exePortable = "$portable\ContextLinkRouter.exe"
    $exeInstalle = "$installe\ContextLinkRouter.exe"

    $config = Get-Content (Join-Path $racine 'contexts.example.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    $config.browser = $script:exePortable   # jamais un vrai navigateur, meme si le mode a blanc fuyait
    $work = $config.contexts | Where-Object alias -eq 'Work'
    $work.claudeConfigDir = "$tmp\Work\claude-config"
    [IO.File]::WriteAllText("$portable\contexts.json", ($config | ConvertTo-Json -Depth 5), (New-Object Text.UTF8Encoding $false))
    $url = 'https://login.example.com/authorize?client_id=x&state=y'

    Test-Cas 'fiche d''identite de l''exe' {
        $v = (Get-Item $script:exePortable).VersionInfo
        Assert-Egal 'No Mix-up Router' $v.ProductName 'produit'
        Assert-Egal 'GuiiuG' $v.CompanyName 'editeur'
        if (-not $v.FileVersion) { throw 'version absente' }
    }

    Test-Cas '--version, et un usage inconnu' {
        $r = Invoke-Routeur $script:exePortable '--version' @{}
        Assert-Egal 0 $r.Code 'code --version'
        Assert-Contient $r.Sortie 'ContextLinkRouter ' 'sortie --version'
        Assert-Egal 2 (Invoke-Routeur $script:exePortable '--inconnu' @{}).Code 'code usage'
    }

    Test-Cas 'contexts : seuls les contextes avec conteneur' {
        $r = Invoke-Natif @{ cmd = 'contexts' }
        Assert-Egal $true $r.ok 'ok'
        Assert-Egal 1 @($r.contexts).Count 'nombre de contextes'
        Assert-Egal 'Work' $r.contexts[0].container 'conteneur'
        Assert-Egal 'blue' $r.contexts[0].color 'couleur'
        Assert-Egal 'briefcase' $r.contexts[0].icon 'icone'
    }

    Test-Cas 'verify : une signature fausse est refusee (et cree la cle)' {
        $r = Invoke-Natif @{ cmd = 'verify'; name = 'Work'; url = $url; ts = (Get-Maintenant); sig = ('0' * 64) }
        Assert-Egal $false $r.ok 'ok'
        if (-not (Test-Path "$portable\state\router.key")) { throw 'cle non creee' }
    }

    Test-Cas 'la cle est chiffree par DPAPI et lisible par son seul proprietaire' {
        $octets = [IO.File]::ReadAllBytes("$portable\state\router.key")
        if ($octets.Length -eq 32) { throw 'cle en clair' }
        Assert-Egal 32 (Get-Cle).Length 'cle dechiffree'
        if (-not (Test-AclProprietaire "$portable\state\router.key")) { throw 'droits trop larges' }
    }

    Test-Cas 'verify : un lien signe a l''instant est accepte, majuscules comprises' {
        $ts = Get-Maintenant
        $sig = Get-Signature 'Work' $url $ts
        Assert-Egal $true (Invoke-Natif @{ cmd = 'verify'; name = 'Work'; url = $url; ts = $ts; sig = $sig }).ok 'minuscules'
        Assert-Egal $true (Invoke-Natif @{ cmd = 'verify'; name = 'Work'; url = $url; ts = $ts; sig = $sig.ToUpper() }).ok 'majuscules'
    }

    Test-Cas 'verify : adresse ou horodatage modifie apres signature' {
        $ts = Get-Maintenant
        $sig = Get-Signature 'Work' $url $ts
        Assert-Egal $false (Invoke-Natif @{ cmd = 'verify'; name = 'Work'; url = "$url&x=1"; ts = $ts; sig = $sig }).ok 'adresse'
        Assert-Egal $false (Invoke-Natif @{ cmd = 'verify'; name = 'Work'; url = $url; ts = ([long]$ts + 1); sig = $sig }).ok 'horodatage'
    }

    Test-Cas 'verify : signature de plus de 2 minutes, ou dans le futur' {
        foreach ($decalage in -121, 121) {
            $ts = ([DateTimeOffset]::UtcNow.ToUnixTimeSeconds() + $decalage).ToString()
            $r = Invoke-Natif @{ cmd = 'verify'; name = 'Work'; url = $url; ts = $ts; sig = (Get-Signature 'Work' $url $ts) }
            Assert-Egal $false $r.ok "decalage $decalage s"
        }
    }

    Test-Cas 'verify : un conteneur hors de contexts.json est refuse, meme bien signe' {
        $ts = Get-Maintenant
        foreach ($nom in 'Admin', 'Personal', '') {
            $r = Invoke-Natif @{ cmd = 'verify'; name = $nom; url = $url; ts = $ts; sig = (Get-Signature $nom $url $ts) }
            Assert-Egal $false $r.ok "conteneur '$nom'"
        }
    }

    Test-Cas 'commande inconnue, message trop long ou illisible' {
        Assert-Egal $false (Invoke-Natif @{ cmd = 'open'; url = $url }).ok 'commande inconnue'
        Assert-Egal $false (Send-Natif ([BitConverter]::GetBytes([int](2 * 1024 * 1024)))).ok 'trop long'
        $corps = [Text.Encoding]::UTF8.GetBytes('pas du json')
        Assert-Egal $false (Send-Natif ([BitConverter]::GetBytes([int]$corps.Length) + $corps)).ok 'illisible'
    }

    Test-Cas 'hors de Claude Desktop, un lien passe tel quel au navigateur' {
        $r = Invoke-Lien $url
        Assert-Egal 0 $r.Code 'code de sortie'
        Assert-Egal $url $r.Action 'lien transmis'
    }

    Test-Cas 'un CLAUDE_CONFIG_DIR qui n''est a aucun contexte ne change rien' {
        Assert-Egal $url (Invoke-Lien $url @{ CLAUDE_CONFIG_DIR = "$tmp\ailleurs" }).Action 'lien transmis'
    }

    Test-Cas 'contexte reconnu par l''environnement : lien signe vers son conteneur' {
        $connexion = 'https://claude.ai/login?returnTo=%2Fnew'
        $r = Invoke-Lien $connexion @{ CLAUDE_CONFIG_DIR = "$tmp\Work\claude-config\" }
        if ($r.Action -notmatch '^ext\+claudectx:name=Work&url=([^&]+)&ts=(\d+)&sig=([0-9a-f]{64})$') { throw "lien inattendu : $($r.Action)" }
        $lu = [Uri]::UnescapeDataString($Matches[1])
        Assert-Egal $connexion $lu 'adresse'
        $v = Invoke-Natif @{ cmd = 'verify'; name = 'Work'; url = $lu; ts = $Matches[2]; sig = $Matches[3] }
        Assert-Egal $true $v.ok 'signature acceptee par l''hote natif'
        Assert-Egal 'Work' (Get-Content "$portable\state\pending-login.txt" -TotalCount 1) 'connexion en cours'
    }

    Test-Cas 'claude:// : confie au contexte qui a lance la connexion' {
        $r = Invoke-Lien 'claude://login/callback?code=x'
        Assert-Egal 'claude Work claude://login/callback?code=x' $r.Action 'action'
    }

    Test-Cas 'claude:// sans connexion en cours : choix du contexte, lien refuse s''il est douteux' {
        Remove-Item "$portable\state\pending-login.txt"
        Assert-Egal 'claude ? claude://login/callback?code=z' (Invoke-Lien 'claude://login/callback?code=z').Action 'choix'
        Assert-Egal 1 (Invoke-Lien 'claude://login/callback?a=b c').Code 'espace'
    }

    Test-Cas 'une ancienne cle en clair reste valable, puis est chiffree' {
        $ancienne = New-Object byte[] 32
        (New-Object Security.Cryptography.RNGCryptoServiceProvider).GetBytes($ancienne)
        [IO.File]::WriteAllBytes("$portable\state\router.key", $ancienne)
        $ts = Get-Maintenant
        $r = Invoke-Natif @{ cmd = 'verify'; name = 'Work'; url = $url; ts = $ts; sig = (Get-Signature 'Work' $url $ts $ancienne) }
        Assert-Egal $true $r.ok 'signature avec l''ancienne cle'
        $octets = [IO.File]::ReadAllBytes("$portable\state\router.key")
        if ($octets.Length -eq 32) { throw 'toujours en clair' }
        Assert-Egal ([BitConverter]::ToString($ancienne)) ([BitConverter]::ToString((Get-Cle))) 'meme cle'
        if (-not (Test-AclProprietaire "$portable\state\router.key")) { throw 'droits trop larges' }
    }

    Test-Cas 'le journal ne garde ni parametres ni signatures' {
        $journal = Get-Content "$portable\state\router.log" -Raw
        foreach ($secret in 'client_id', 'state=y', 'code=x', 'returnTo', 'sig=') {
            if ($journal -match [regex]::Escape($secret)) { throw "le journal contient '$secret'" }
        }
        Assert-Contient $journal '(environnement)' 'methode de reconnaissance'
    }

    # ---------- installation, sans contexts.json a cote de l'exe ----------
    $envInstall = @{ LOCALAPPDATA = $local; APPDATA = $roaming; NOMIXUP_TEST_REGISTRY = $regTest }
    $cle = "HKCU:\$regTest"
    $profil = "$roaming\Mozilla\Firefox\Profiles\abc.default"
    New-Item -ItemType Directory -Force $profil | Out-Null
    [IO.File]::WriteAllText("$roaming\Mozilla\Firefox\profiles.ini", "[Profile0]`r`nName=default`r`nIsRelative=1`r`nPath=Profiles/abc.default`r`n")
    [IO.File]::WriteAllText("$profil\extensions.json", '{"addons":[{"id":"mister-no-mixup@mister-guiiug","version":"1.0.0","active":true}]}')

    Test-Cas '--install : configuration, manifeste natif et registre' {
        $r = Invoke-Routeur $exeInstalle '--install --quiet' $envInstall
        Assert-Egal 0 $r.Code "code de sortie ($($r.Sortie))"
        if (-not (Test-Path "$local\NoMixup\contexts.json")) { throw 'contexts.json non cree' }
        $manifeste = "$local\NoMixup\native-host\claude_contexts.json"
        $m = Get-Content $manifeste -Raw | ConvertFrom-Json
        Assert-Egal $exeInstalle $m.path 'chemin du manifeste'
        Assert-Egal 'mister-no-mixup@mister-guiiug' (@($m.allowed_extensions) -join ',') 'extensions autorisees'
        Assert-Egal $manifeste (Get-Item "$cle\Mozilla\NativeMessagingHosts\claude_contexts").GetValue('') 'cle de l''hote natif'
        Assert-Contient (Get-Item "$cle\Classes\ContextLinkRouterURL\shell\open\command").GetValue('') $exeInstalle 'commande'
        Assert-Egal 'ContextLinkRouterURL' (Get-ItemProperty "$cle\Clients\StartMenuInternet\ContextLinkRouter\Capabilities\URLAssociations").https 'association https'
    }

    Test-Cas '--status : signale le navigateur par defaut manquant' {
        $r = Invoke-Routeur $exeInstalle '--status' $envInstall
        Assert-Egal 1 $r.Code 'code de sortie'
        Assert-Contient $r.Sortie '[ok] declare comme navigateur' 'navigateur declare'
        Assert-Contient $r.Sortie '[ok] hote natif claude_contexts (HKCU)' 'hote natif'
        Assert-Contient $r.Sortie '[ok] No Mix-up 1.0.0 active' 'extension'
        Assert-Contient $r.Sortie '[!!] navigateur par defaut pour https' 'navigateur par defaut'
        Assert-Contient $r.Sortie '[!!] contexts.json : aucun contexte' 'contextes sans conteneur'
    }

    Test-Cas '--status : navigateur par defaut choisi' {
        foreach ($s in 'http', 'https') {
            $k = "$cle\Microsoft\Windows\Shell\Associations\UrlAssociations\$s\UserChoice"
            New-Item -Force $k | Out-Null
            Set-ItemProperty $k -Name ProgId -Value 'ContextLinkRouterURL'
        }
        $r = Invoke-Routeur $exeInstalle '--status' $envInstall
        Assert-Contient $r.Sortie '[ok] navigateur par defaut pour https' 'https'
        Assert-Contient $r.Sortie '[ok] navigateur par defaut pour http' 'http'
    }

    Test-Cas '--uninstall : registre et manifeste retires, configuration gardee' {
        $r = Invoke-Routeur $exeInstalle '--uninstall --quiet' $envInstall
        Assert-Egal 0 $r.Code 'code de sortie'
        foreach ($k in 'Classes\ContextLinkRouterURL', 'Classes\ContextLinkRouterHTML', 'Clients\StartMenuInternet\ContextLinkRouter', 'Mozilla\NativeMessagingHosts\claude_contexts') {
            if (Test-Path "$cle\$k") { throw "cle restante : $k" }
        }
        if (Test-Path "$local\NoMixup\native-host\claude_contexts.json") { throw 'manifeste restant' }
        if (-not (Test-Path "$local\NoMixup\contexts.json")) { throw 'contexts.json supprime' }
    }
}
finally {
    Remove-Item "HKCU:\$regTest" -Recurse -Force -ErrorAction SilentlyContinue
    if (-not (Get-ChildItem 'HKCU:\Software\NoMixupTests' -ErrorAction SilentlyContinue)) {
        Remove-Item 'HKCU:\Software\NoMixupTests' -Force -ErrorAction SilentlyContinue
    }
    Remove-Item $tmp -Recurse -Force -ErrorAction SilentlyContinue
}

Write-Host ""
Write-Host "$($script:total - $script:echecs)/$($script:total) tests reussis"
if ($script:echecs -gt 0) { exit 1 }
