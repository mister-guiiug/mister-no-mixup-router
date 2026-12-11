<h1 align="center">No Mix-up Router</h1>

<p align="center">
  <strong>The Windows side of <a href="https://github.com/mister-guiiug/mister-no-mixup">No Mix-up</a>: each Claude Desktop context opens its links in its own Firefox container.</strong>
</p>

<p align="center">
  <a href="https://github.com/mister-guiiug/mister-no-mixup-router/actions/workflows/ci.yml"><img src="https://github.com/mister-guiiug/mister-no-mixup-router/actions/workflows/ci.yml/badge.svg" alt="CI"></a>
  <img src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078d4" alt="Windows 10 | 11">
  <img src="https://img.shields.io/badge/.NET%2010-NativeAOT-512bd4" alt=".NET 10 NativeAOT">
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-green" alt="MIT"></a>
</p>

<p align="center">
  <a href="README.fr.md">Lire en français</a>
  · <a href="https://github.com/mister-guiiug/mister-no-mixup/blob/main/docs/NATIF.md">Link format and native messages</a>
  · <a href="docs/MAINTAINING.md">Maintaining</a>
</p>

## What it does

`ContextLinkRouter.exe` is one native program (no .NET runtime to install) with
two roles:

1. **Default browser for Windows.** When a Claude Desktop context opens a link,
   the router recognises the context and hands the link to Firefox, signed, as
   `ext+claudectx:`. The No Mix-up extension then opens it in the context's
   container. Any other link goes to your real browser unchanged.
2. **Native messaging host** `claude_contexts`. Firefox starts it when No Mix-up
   asks for the list of contexts or checks a link's signature.

How the context is recognised:

- first from the router's own environment: each context's Claude Desktop runs
  with its own `CLAUDE_CONFIG_DIR` (`claudeConfigDir` in `contexts.json`), which
  it passes on to the program that opens its links;
- otherwise from the parent processes: the `claude.exe` of the Claude Desktop
  package and the `--user-data-dir` of its command line (`profileDir`).

Links are signed with HMAC-SHA256 and are valid for 2 minutes. The key is created
on first use, encrypted with DPAPI for your Windows user, and readable only by
you. The extension opens a signed link to a declared container without asking;
anything else asks first, or is refused.

## Install

Requirements: Windows 10 or 11 (x64), Firefox 142 or later, and the
[No Mix-up](https://github.com/mister-guiiug/mister-no-mixup) extension.

1. Download `ContextLinkRouter.exe` from the
   [latest release](https://github.com/mister-guiiug/mister-no-mixup-router/releases/latest)
   and put it in a folder of its own. In a company, prefer a folder users cannot
   write to, such as `C:\Program Files\No Mix-up Router\` (copied there by an
   administrator): Firefox runs this program as a trusted host.
2. Register it for your Windows user (no admin rights):

   ```powershell
   & "C:\Program Files\No Mix-up Router\ContextLinkRouter.exe" --install
   ```

   It creates `%LOCALAPPDATA%\NoMixup\contexts.json`, writes the native host
   manifest, declares the router as a browser, and opens **Default apps**:
   choose **ContextLinkRouter** as the web browser. Windows does not let a
   program make itself the default.
3. Declare your contexts in `contexts.json` (below), then restart Firefox.
4. Check everything:

   ```powershell
   & "C:\Program Files\No Mix-up Router\ContextLinkRouter.exe" --status | Out-Host
   ```

| Command                 | Effect                                                                             |
| ----------------------- | ---------------------------------------------------------------------------------- |
| `--install [--quiet]`   | register browser and native host for the current user; `--quiet`: no Settings page |
| `--uninstall [--quiet]` | remove both; `contexts.json` and the key stay                                      |
| `--status`              | diagnostic: configuration, key, registration, default browser, native host, extension in each Firefox profile |
| `--version`             | version                                                                            |

Exit codes: 0 fine, 1 something to fix, 2 wrong usage. Piping the output
(`| Out-Host`) makes PowerShell wait for the program.

**Configuration folder:** `NOMIXUP_HOME` if set; otherwise the exe's folder if it
holds a `contexts.json` (portable mode, as in `C:\ClaudeContexts`); otherwise
`%LOCALAPPDATA%\NoMixup`.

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

| Field                         | Meaning                                                                                                             |
| ----------------------------- | ------------------------------------------------------------------------------------------------------------------- |
| `browser`                     | your real browser, for every link that does not come from a context                                                 |
| `firefoxProtocol`             | `ext+claudectx` for No Mix-up (signed links); `ext+container` for the unsigned "Open external links in a container" |
| `alias`                       | the context's name                                                                                                  |
| `profileDir`                  | the `--user-data-dir` its Claude Desktop runs with; empty for the default profile                                   |
| `workDir`                     | optional; working folder when the router starts Claude Desktop                                                      |
| `claudeConfigDir`             | its `CLAUDE_CONFIG_DIR`; recognises the context without looking at other processes                                  |
| `firefoxContainer`            | the container its links open in; no container: links go to `browser` unchanged                                      |
| `firefoxColor`, `firefoxIcon` | optional; No Mix-up applies them to the container when Firefox starts                                                |
| `claudeExe`                   | optional; Claude Desktop's executable (default: its `claude-desktop.exe` alias)                                     |

## `claude://` links

A `claude://` link ends a sign-in. The router hands it to the Claude Desktop of
the context that opened a sign-in page less than 10 minutes ago; otherwise a
Windows dialog asks which context. Claude Desktop is started with that context's
`--user-data-dir`, working folder and `CLAUDE_CONFIG_DIR`.

## Privacy and security

- No network access, no telemetry. The router reads `contexts.json`, its key, and
  (only when the environment does not tell the context) the list of processes.
- The log (`state\router.log`, capped at 1 MB) keeps the scheme, host and path of
  each link: never its parameters, signature or tokens.
- Never asks for elevation (`asInvoker`); everything lives in `HKCU` and your
  profile.
- Every release is built and tested on GitHub-hosted runners and comes with a
  [build provenance attestation](https://docs.github.com/en/actions/how-tos/secure-your-work/use-artifact-attestations/use-artifact-attestations):

  ```powershell
  gh attestation verify ContextLinkRouter.exe -R mister-guiiug/mister-no-mixup-router
  ```

## Code signing policy

Releases are meant to be Authenticode-signed through
[SignPath Foundation](https://signpath.org/), which provides free code signing
to open source projects. **The project has not been accepted yet: current
releases are unsigned**, and the build attestation above is the way to check
them. Once accepted, this section will carry SignPath's notice, and every
signed release will be built from this repository by GitHub Actions and
approved by hand.

- Committers and approvers: [GuiiuG](https://github.com/mister-guiiug).
- This program does not transfer any information to other networked systems.

## Develop

```powershell
.\build.ps1
```

```powershell
.\tests\Test-Router.ps1
```

`build.ps1` uses the .NET 10 SDK (`global.json`, from `PATH` or
`%USERPROFILE%\.dotnet`). Without `-Aot` it builds a regular exe for local tests
(needs the .NET 10 runtime); `-Aot` builds the single native exe and needs the
Visual Studio C++ tools, present on GitHub's Windows runners. The CI builds with
`-Aot` and runs the tests on that exe.

The tests are black-box: in a temporary folder and under a test registry key
(`NOMIXUP_TEST_REGISTRY`), they exercise the native host, signed links (valid,
tampered, expired, undeclared container), recognition through the environment,
`claude://` links, the DPAPI key and the migration of an old plain key,
`--install`, `--status` and `--uninstall`. `CONTEXT_ROUTER_DRYRUN=1` writes the
built action to `state\dryrun-last.txt` instead of performing it.

PowerShell scripts stay ASCII: Windows PowerShell 5.1 reads a UTF-8 file without
BOM as ANSI. The CI checks it.

## Licence

[MIT](LICENSE)
