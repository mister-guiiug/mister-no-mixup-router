<h1 align="center">No Mix-up Router</h1>

<p align="center">
  <strong>Le côté Windows de <a href="https://github.com/mister-guiiug/mister-no-mixup">No Mix-up</a> : chaque contexte Claude Desktop ouvre ses liens dans son propre conteneur Firefox.</strong>
</p>

<p align="center">
  <a href="https://github.com/mister-guiiug/mister-no-mixup-router/actions/workflows/ci.yml"><img src="https://github.com/mister-guiiug/mister-no-mixup-router/actions/workflows/ci.yml/badge.svg" alt="CI"></a>
  <img src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078d4" alt="Windows 10 | 11">
  <img src="https://img.shields.io/badge/.NET%2010-NativeAOT-512bd4" alt=".NET 10 NativeAOT">
  <a href="LICENSE"><img src="https://img.shields.io/badge/licence-MIT-green" alt="MIT"></a>
</p>

<p align="center">
  <a href="README.md">Read in English</a>
  · <a href="https://github.com/mister-guiiug/mister-no-mixup/blob/main/docs/NATIF.md">Format des liens et messages natifs</a>
  · <a href="docs/MAINTENANCE.fr.md">Maintenance</a>
</p>

## Ce qu'il fait

`ContextLinkRouter.exe` est un seul programme natif (aucun runtime .NET à
installer) à deux rôles :

1. **Navigateur par défaut de Windows.** Quand un contexte Claude Desktop ouvre
   un lien, le routeur reconnaît le contexte et confie le lien à Firefox, signé,
   en `ext+claudectx:`. L'extension No Mix-up l'ouvre alors dans le conteneur du
   contexte. Tout autre lien part tel quel vers ton vrai navigateur.
2. **Hôte native messaging** `claude_contexts`. Firefox le lance quand No Mix-up
   demande la liste des contextes ou vérifie la signature d'un lien.

Comment le contexte est reconnu :

- d'abord par l'environnement du routeur : le Claude Desktop de chaque contexte
  tourne avec son propre `CLAUDE_CONFIG_DIR` (`claudeConfigDir` dans
  `contexts.json`), qu'il transmet au programme qui ouvre ses liens ;
- sinon par les processus parents : le `claude.exe` du paquet Claude Desktop et
  le `--user-data-dir` de sa ligne de commande (`profileDir`).

Les liens sont signés en HMAC-SHA256 et valables 2 minutes. La clé est créée au
premier usage, chiffrée par DPAPI pour ton utilisateur Windows et lisible par toi
seul. L'extension ouvre sans demander un lien signé vers un conteneur déclaré ;
tout le reste demande confirmation, ou est refusé.

## Installer

Prérequis : Windows 10 ou 11 (x64), Firefox 142 ou plus récent, et l'extension
[No Mix-up](https://github.com/mister-guiiug/mister-no-mixup).

1. Télécharge `ContextLinkRouter.exe` depuis la
   [dernière version](https://github.com/mister-guiiug/mister-no-mixup-router/releases/latest)
   et range-le dans un dossier à lui. En entreprise, préfère un dossier où les
   utilisateurs ne peuvent pas écrire, comme `C:\Program Files\No Mix-up Router\`
   (copié par un administrateur) : Firefox lance ce programme comme un hôte de
   confiance.
2. Déclare-le pour ton utilisateur Windows (sans droits admin) :

   ```powershell
   & "C:\Program Files\No Mix-up Router\ContextLinkRouter.exe" --install
   ```

   Il crée `%LOCALAPPDATA%\NoMixup\contexts.json`, écrit le manifeste de l'hôte
   natif, déclare le routeur comme navigateur et ouvre **Applications par
   défaut** : choisis **ContextLinkRouter** comme navigateur web. Windows ne
   laisse aucun programme se mettre par défaut tout seul.
3. Déclare tes contextes dans `contexts.json` (plus bas), puis redémarre Firefox.
4. Vérifie l'ensemble :

   ```powershell
   & "C:\Program Files\No Mix-up Router\ContextLinkRouter.exe" --status | Out-Host
   ```

| Commande                | Effet                                                                                           |
| ----------------------- | ----------------------------------------------------------------------------------------------- |
| `--install [--quiet]`   | déclare navigateur et hôte natif pour l'utilisateur courant ; `--quiet` : sans ouvrir Paramètres |
| `--uninstall [--quiet]` | retire les deux ; `contexts.json` et la clé restent                                             |
| `--status`              | diagnostic : configuration, clé, déclaration, navigateur par défaut, hôte natif, extension dans chaque profil Firefox |
| `--version`             | version                                                                                         |

Codes de sortie : 0 tout va bien, 1 un point à corriger, 2 mauvais usage.
Rediriger la sortie (`| Out-Host`) fait attendre PowerShell jusqu'à la fin du
programme.

**Dossier de configuration :** `NOMIXUP_HOME` s'il est défini ; sinon le dossier
de l'exe s'il contient un `contexts.json` (mode portable, comme dans
`C:\ClaudeContexts`) ; sinon `%LOCALAPPDATA%\NoMixup`.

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
      "workDir": "C:\\ClaudeContexts\\Work\\work",
      "claudeConfigDir": "C:\\ClaudeContexts\\Work\\claude-config",
      "firefoxContainer": "Work",
      "firefoxColor": "blue",
      "firefoxIcon": "briefcase"
    }
  ]
}
```

| Champ                         | Rôle                                                                                                                        |
| ----------------------------- | --------------------------------------------------------------------------------------------------------------------------- |
| `browser`                     | ton vrai navigateur, pour tous les liens qui ne viennent pas d'un contexte                                                  |
| `firefoxProtocol`             | `ext+claudectx` pour No Mix-up (liens signés) ; `ext+container` pour « Open external links in a container », sans signature |
| `alias`                       | le nom du contexte                                                                                                          |
| `profileDir`                  | le `--user-data-dir` avec lequel tourne son Claude Desktop ; vide pour le profil par défaut                                 |
| `workDir`                     | facultatif ; dossier de travail quand le routeur lance Claude Desktop                                                       |
| `claudeConfigDir`             | son `CLAUDE_CONFIG_DIR` ; reconnaît le contexte sans examiner les autres processus                                          |
| `firefoxContainer`            | le conteneur où s'ouvrent ses liens ; sans conteneur, ses liens partent tels quels vers `browser`                           |
| `firefoxColor`, `firefoxIcon` | facultatifs ; No Mix-up les applique au conteneur au démarrage de Firefox                                                   |
| `claudeExe`                   | facultatif ; l'exécutable de Claude Desktop (par défaut son alias `claude-desktop.exe`)                                     |

## Les liens `claude://`

Un lien `claude://` termine une connexion. Le routeur le confie au Claude
Desktop du contexte qui a ouvert une page de connexion il y a moins de
10 minutes ; sinon une boîte de dialogue Windows demande le contexte. Claude
Desktop est lancé avec le `--user-data-dir`, le dossier de travail et le
`CLAUDE_CONFIG_DIR` de ce contexte.

## Vie privée et sécurité

- Aucun accès réseau, aucune télémétrie. Le routeur lit `contexts.json`, sa clé
  et (seulement quand l'environnement ne dit pas le contexte) la liste des
  processus.
- Le journal (`state\router.log`, plafonné à 1 Mo) garde le schéma, l'hôte et le
  chemin de chaque lien : jamais ses paramètres, sa signature ni ses jetons.
- Ne demande jamais d'élévation (`asInvoker`) ; tout se passe dans `HKCU` et ton
  profil.
- Chaque version est compilée et testée sur des runneurs hébergés par GitHub, et
  accompagnée d'une
  [attestation de provenance](https://docs.github.com/fr/actions/how-tos/secure-your-work/use-artifact-attestations/use-artifact-attestations) :

  ```powershell
  gh attestation verify ContextLinkRouter.exe -R mister-guiiug/mister-no-mixup-router
  ```

## Signature du code

Les versions ont vocation à être signées (Authenticode) par
[SignPath Foundation](https://signpath.org/), qui signe gratuitement les projets
open source. **Le projet n'est pas encore accepté : les versions actuelles ne
sont pas signées**, et l'attestation ci-dessus permet de les vérifier. Une fois
le projet accepté, cette section portera la mention de SignPath, et chaque
version signée sera compilée depuis ce dépôt par GitHub Actions puis approuvée à
la main.

- Auteurs et approbateurs : [GuiiuG](https://github.com/mister-guiiug).
- Ce programme ne transmet aucune information à d'autres systèmes en réseau.

## Développer

```powershell
.\build.ps1
```

```powershell
.\tests\Test-Router.ps1
```

`build.ps1` utilise le SDK .NET 10 (`global.json`, trouvé dans le `PATH` ou
`%USERPROFILE%\.dotnet`). Sans `-Aot`, il compile un exe classique pour les
tests locaux (il lui faut le runtime .NET 10) ; `-Aot` compile l'exe natif unique
et demande les outils C++ de Visual Studio, présents sur les runneurs Windows de
GitHub. La CI compile avec `-Aot` et passe les tests sur cet exe-là.

Les tests sont en boîte noire : dans un dossier temporaire et sous une clé de
registre de test (`NOMIXUP_TEST_REGISTRY`), ils éprouvent l'hôte natif, les liens
signés (valides, modifiés, expirés, conteneur non déclaré), la reconnaissance par
l'environnement, les liens `claude://`, la clé DPAPI et la reprise d'une ancienne
clé en clair, `--install`, `--status` et `--uninstall`. `CONTEXT_ROUTER_DRYRUN=1`
écrit l'action construite dans `state\dryrun-last.txt` au lieu de l'exécuter.

Les scripts PowerShell restent en ASCII : Windows PowerShell 5.1 lit un fichier
UTF-8 sans BOM comme de l'ANSI. La CI le vérifie.

## Licence

[MIT](LICENSE)
