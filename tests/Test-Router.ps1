<#
.SYNOPSIS
  Tests de ContextLinkRouter.exe : hote native messaging (contexts, verify) et lien
  passe tel quel hors de Claude Desktop. Compile l'exe dans un dossier temporaire,
  avec son propre contexts.json et sa propre cle : rien n'est touche sur la machine.

.EXAMPLE
  .\tests\Test-Router.ps1
#>
$ErrorActionPreference = 'Stop'
$racine = Split-Path $PSScriptRoot -Parent
$dossier = Join-Path ([IO.Path]::GetTempPath()) ("clr-tests-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $dossier | Out-Null
$exe = Join-Path $dossier 'ContextLinkRouter.exe'
$script:echecs = 0
$script:total = 0

function Test-Cas([string]$nom, [scriptblock]$corps) {
    $script:total++
    try { & $corps; Write-Host "ok   $nom" }
    catch { $script:echecs++; Write-Host "ECHEC $nom : $($_.Exception.Message)" }
}
function Assert-Egal($attendu, $obtenu, [string]$quoi) {
    if ("$attendu" -ne "$obtenu") { throw "$quoi : attendu '$attendu', obtenu '$obtenu'" }
}

# Sans cela, Process ecrit un BOM UTF-8 en tete de l'entree standard redirigee
# (encodage de la console, ecrit des le demarrage) : la longueur lue serait fausse.
[Console]::InputEncoding = New-Object Text.UTF8Encoding $false

# Un message au format native messaging (longueur sur 4 octets + JSON UTF-8), une reponse.
function Send-Natif([byte[]]$octets) {
    $psi = New-Object Diagnostics.ProcessStartInfo $exe
    $psi.Arguments = "`"$dossier\native-host\claude_contexts.json`" mister-no-mixup@mister-guiiug"
    $psi.UseShellExecute = $false
    $psi.RedirectStandardInput = $true
    $psi.RedirectStandardOutput = $true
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
function Get-Signature([string]$conteneur, [string]$url, [string]$ts) {
    $h = New-Object Security.Cryptography.HMACSHA256 (, [IO.File]::ReadAllBytes("$dossier\state\router.key"))
    $mac = $h.ComputeHash([Text.Encoding]::UTF8.GetBytes("$conteneur`n$url`n$ts"))
    return (($mac | ForEach-Object { $_.ToString('x2') }) -join '')
}
function Get-Maintenant { [DateTimeOffset]::UtcNow.ToUnixTimeSeconds().ToString() }

try {
    & (Join-Path $racine 'build.ps1') -Out $exe | Out-Null
    $config = Get-Content (Join-Path $racine 'contexts.example.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    $config.browser = $exe   # jamais un vrai navigateur, meme si le mode a blanc fuyait
    [IO.File]::WriteAllText("$dossier\contexts.json", ($config | ConvertTo-Json -Depth 5), (New-Object Text.UTF8Encoding $false))
    $url = 'https://login.example.com/authorize?client_id=x&state=y'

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
        if (-not (Test-Path "$dossier\state\router.key")) { throw 'cle non creee' }
        Assert-Egal 32 (Get-Item "$dossier\state\router.key").Length 'taille de la cle'
    }

    Test-Cas 'verify : la cle n''est lisible que par son proprietaire' {
        $acl = Get-Acl "$dossier\state\router.key"
        Assert-Egal $true $acl.AreAccessRulesProtected 'heritage coupe'
        $regles = @($acl.Access)
        Assert-Egal 1 $regles.Count 'nombre de regles'
        Assert-Egal ([Security.Principal.WindowsIdentity]::GetCurrent().User.Value) `
            $regles[0].IdentityReference.Translate([Security.Principal.SecurityIdentifier]).Value 'titulaire'
    }

    Test-Cas 'verify : un lien signe a l''instant est accepte, majuscules comprises' {
        $ts = Get-Maintenant
        $sig = Get-Signature 'Work' $url $ts
        Assert-Egal $true (Invoke-Natif @{ cmd = 'verify'; name = 'Work'; url = $url; ts = $ts; sig = $sig }).ok 'minuscules'
        Assert-Egal $true (Invoke-Natif @{ cmd = 'verify'; name = 'Work'; url = $url; ts = $ts; sig = $sig.ToUpper() }).ok 'majuscules'
    }

    Test-Cas 'verify : adresse ou conteneur modifie apres signature' {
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
        $r = Invoke-Natif @{ cmd = 'open'; url = $url }
        Assert-Egal $false $r.ok 'commande inconnue'
        $r = Send-Natif ([BitConverter]::GetBytes([int](2 * 1024 * 1024)))
        Assert-Egal $false $r.ok 'trop long'
        $corps = [Text.Encoding]::UTF8.GetBytes('pas du json')
        $r = Send-Natif ([BitConverter]::GetBytes([int]$corps.Length) + $corps)
        Assert-Egal $false $r.ok 'illisible'
    }

    Test-Cas 'hors de Claude Desktop, un lien passe tel quel au navigateur' {
        $env:CONTEXT_ROUTER_DRYRUN = '1'
        try {
            $p = Start-Process $exe -ArgumentList "`"$url`"" -PassThru -Wait
            Assert-Egal 0 $p.ExitCode 'code de sortie'
            Assert-Egal $url (Get-Content "$dossier\state\dryrun-last.txt" -Raw) 'lien transmis'
        }
        finally { Remove-Item Env:CONTEXT_ROUTER_DRYRUN }
    }

    Test-Cas 'claude:// sans les scripts du lanceur : refuse et journalise' {
        $env:CONTEXT_ROUTER_DRYRUN = '1'
        try {
            $p = Start-Process $exe -ArgumentList 'claude://login/callback?code=x' -PassThru -Wait
            Assert-Egal 1 $p.ExitCode 'code de sortie'
            if (-not (Select-String -Path "$dossier\state\router.log" -Pattern 'script absent' -Quiet)) { throw 'non journalise' }
        }
        finally { Remove-Item Env:CONTEXT_ROUTER_DRYRUN }
    }

    Test-Cas 'le journal ne garde ni parametres ni signatures' {
        $journal = Get-Content "$dossier\state\router.log" -Raw
        foreach ($secret in 'client_id', 'state=y', 'code=x') {
            if ($journal -match [regex]::Escape($secret)) { throw "le journal contient '$secret'" }
        }
    }
}
finally {
    Remove-Item $dossier -Recurse -Force -ErrorAction SilentlyContinue
}

Write-Host ""
Write-Host "$($script:total - $script:echecs)/$($script:total) tests reussis"
if ($script:echecs -gt 0) { exit 1 }
