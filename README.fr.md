<h1 align="center">No Mix-up Router</h1>

<p align="center">
  <strong>Le côté Windows de <a href="https://github.com/mister-guiiug/mister-no-mixup">No Mix-up</a> : chaque contexte Claude Desktop ouvre ses liens dans son propre conteneur Firefox.</strong>
</p>

<p align="center">
  <a href="https://github.com/mister-guiiug/mister-no-mixup-router/actions/workflows/ci.yml"><img src="https://github.com/mister-guiiug/mister-no-mixup-router/actions/workflows/ci.yml/badge.svg" alt="CI"></a>
  <img src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078d4" alt="Windows 10 | 11">
  <img src="https://img.shields.io/badge/.NET%20Framework-4.x-512bd4" alt=".NET Framework 4.x">
  <a href="LICENSE"><img src="https://img.shields.io/badge/licence-MIT-green" alt="MIT"></a>
</p>

<p align="center">
  <a href="README.md">Read in English</a>
  · <a href="https://github.com/mister-guiiug/mister-no-mixup/blob/main/docs/NATIF.md">Format des liens et messages natifs</a>
</p>

## Ce qu'il fait

`ContextLinkRouter.exe` est un petit programme à deux rôles :

1. **Navigateur par défaut de Windows.** Quand un lien s'ouvre, il remonte les
   processus parents. Si c'est une fenêtre Claude Desktop qui l'a ouvert, le
   `--user-data-dir` de son `claude.exe` dit à quel contexte elle appartient
   (`profileDir` dans `contexts.json`). Le lien est alors signé et confié à
   Firefox en `ext+claudectx:`, pour que l'extension No Mix-up l'ouvre dans le
   conteneur du contexte. Tout autre lien part tel quel vers ton vrai navigateur.
2. **Hôte native messaging** `claude_contexts`. Firefox le lance quand No Mix-up
   demande la liste des contextes ou vérifie la signature d'un lien.

Les liens sont signés en HMAC-SHA256 et valables 2 minutes. La clé
(`state\router.key`, 32 octets aléatoires) est créée au premier usage, lisible
par ton seul utilisateur Windows, et ne quitte jamais la machine. L'extension
ouvre sans demander un lien signé vers un conteneur déclaré ; tout le reste
demande confirmation, ou est refusé.

## Installer

Prérequis : Windows 10 ou 11 (le .NET Framework 4.x nécessaire est livré avec
Windows), Firefox 142 ou plus récent, et l'extension
[No Mix-up](https://github.com/mister-guiiug/mister-no-mixup).

1. Prends le zip de la [dernière version](https://github.com/mister-guiiug/mister-no-mixup-router/releases/latest)
   (ou compile-le, plus bas) et décompresse-le dans un dossier à lui, par
   exemple `C:\ClaudeContexts`.
2. Copie `contexts.example.json` en `contexts.json` et déclares-y tes contextes
   (plus bas).
3. Dans PowerShell, depuis ce dossier :

   ```powershell
   .\Register-NativeHost.ps1
   ```

   ```powershell
   .\Register-ContextLinkRouter.ps1
   ```

   Le second script déclare le routeur comme navigateur (utilisateur courant
   seulement, sans droits admin) et ouvre **Applications par défaut** : choisis
   **ContextLinkRouter** comme navigateur web. Windows ne laisse aucun programme
   se mettre par défaut tout seul.

4. Redémarre Firefox.

## contexts.json

```json
{
  "browser": "C:\\Program Files\\Mozilla Firefox\\firefox.exe",
  "firefoxProtocol": "ext+claudectx",
  "contexts": [
    { "alias": "Personal", "profileDir": "" },
    {
      "alias": "Work",
      "profileDir": "C:\\ClaudeContexts\\Work\\profile",
      "firefoxContainer": "Work",
      "firefoxColor": "blue",
      "firefoxIcon": "briefcase"
    }
  ]
}
```

| Champ              | Rôle                                                                                                                   |
| ------------------ | ---------------------------------------------------------------------------------------------------------------------- |
| `browser`          | ton vrai navigateur, pour tous les liens qui ne viennent pas d'un contexte                                             |
| `firefoxProtocol`  | `ext+claudectx` pour No Mix-up (liens signés) ; `ext+container` pour « Open external links in a container », sans signature |
| `alias`            | le nom du contexte                                                                                                     |
| `profileDir`       | le `--user-data-dir` avec lequel tourne son Claude Desktop ; vide pour le profil par défaut                            |
| `firefoxContainer` | le conteneur où s'ouvrent ses liens ; sans conteneur, ses liens partent tels quels vers `browser`                      |
| `firefoxColor`, `firefoxIcon` | facultatifs ; No Mix-up les applique au conteneur au démarrage de Firefox                                   |

## Les liens `claude://`

Quand le routeur reçoit un lien `claude://` (la fin d'une connexion), il le
confie à `Launch-ClaudeContext.ps1` (le contexte qui a lancé la connexion il y
a moins de 10 minutes) ou à `Complete-ClaudeSignIn.ps1` (qui demande le
contexte). Ces scripts appartiennent à un lanceur multi-contexte et ne font pas
partie de ce dépôt : sans eux, le lien est refusé et journalisé.

## Vie privée

- Le journal (`state\router.log`, plafonné à 1 Mo) garde le schéma, l'hôte et
  le chemin de chaque lien : jamais ses paramètres, sa signature ni ses jetons.
- Aucun accès réseau : le routeur ne lit que `contexts.json`, sa clé et la
  liste des processus.

## Désinstaller

```powershell
.\Unregister-ContextLinkRouter.ps1
```

Il retire la déclaration de navigateur et l'hôte natif, puis ouvre
**Applications par défaut** pour remettre Firefox. Supprime ensuite le dossier.

## Développer

```powershell
.\build.ps1
```

```powershell
.\tests\Test-Router.ps1
```

`build.ps1` compile avec le `csc` du .NET Framework livré avec Windows : ni
SDK, ni Visual Studio. Les tests compilent dans un dossier temporaire, avec
leurs propres `contexts.json` et clé, et éprouvent l'hôte natif (`contexts`,
`verify` : liens valides, modifiés, expirés et non déclarés) et le passage tel
quel des liens qui ne viennent pas de Claude Desktop.
`CONTEXT_ROUTER_DRYRUN=1` écrit le lien construit dans `state\dryrun-last.txt`
au lieu de l'ouvrir.

Scripts et source restent en ASCII : Windows PowerShell 5.1 lit un fichier
UTF-8 sans BOM comme de l'ANSI. La CI le vérifie.

Pousser une étiquette `v<version>` publie une version avec le zip et son
SHA256.

## Licence

[MIT](LICENSE)
