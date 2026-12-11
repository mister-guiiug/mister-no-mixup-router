<h1 align="center">No Mix-up Router</h1>

<p align="center">
  <strong>The Windows side of <a href="https://github.com/mister-guiiug/mister-no-mixup">No Mix-up</a>: each Claude Desktop context opens its links in its own Firefox container.</strong>
</p>

<p align="center">
  <a href="https://github.com/mister-guiiug/mister-no-mixup-router/actions/workflows/ci.yml"><img src="https://github.com/mister-guiiug/mister-no-mixup-router/actions/workflows/ci.yml/badge.svg" alt="CI"></a>
  <img src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078d4" alt="Windows 10 | 11">
  <img src="https://img.shields.io/badge/.NET%20Framework-4.x-512bd4" alt=".NET Framework 4.x">
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-green" alt="MIT"></a>
</p>

<p align="center">
  <a href="README.fr.md">Lire en français</a>
  · <a href="https://github.com/mister-guiiug/mister-no-mixup/blob/main/docs/NATIF.md">Link format and native messages</a>
</p>

## What it does

`ContextLinkRouter.exe` is a small program with two roles:

1. **Default browser for Windows.** When a link is opened, it looks up the
   parent processes. If a Claude Desktop window opened it, the `--user-data-dir`
   of that `claude.exe` tells which context it belongs to (`profileDir` in
   `contexts.json`). The link is then signed and handed to Firefox as
   `ext+claudectx:`, for the No Mix-up extension to open in the context's
   container. Any other link goes to your real browser unchanged.
2. **Native messaging host** `claude_contexts`. Firefox starts it when No Mix-up
   asks for the list of contexts or checks a link's signature.

Links are signed with HMAC-SHA256 and are valid for 2 minutes. The key
(`state\router.key`, 32 random bytes) is created on first use, readable only by
your Windows user, and never leaves the machine. The extension opens a signed
link to a declared container without asking; anything else asks first, or is
refused.

## Install

Requirements: Windows 10 or 11 (the .NET Framework 4.x it needs ships with
Windows), Firefox 142 or later, and the
[No Mix-up](https://github.com/mister-guiiug/mister-no-mixup) extension.

1. Take the zip from the [latest release](https://github.com/mister-guiiug/mister-no-mixup-router/releases/latest)
   (or build it, below) and unzip it into a folder of its own, for example
   `C:\ClaudeContexts`.
2. Copy `contexts.example.json` to `contexts.json` and declare your contexts
   (below).
3. In PowerShell, from that folder:

   ```powershell
   .\Register-NativeHost.ps1
   ```

   ```powershell
   .\Register-ContextLinkRouter.ps1
   ```

   The second script declares the router as a browser (current user only, no
   admin rights) and opens **Default apps**: choose **ContextLinkRouter** as the
   web browser. Windows does not let a program make itself the default.

4. Restart Firefox.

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

| Field              | Meaning                                                                                                              |
| ------------------ | -------------------------------------------------------------------------------------------------------------------- |
| `browser`          | your real browser, for every link that does not come from a context                                                  |
| `firefoxProtocol`  | `ext+claudectx` for No Mix-up (signed links); `ext+container` for the unsigned "Open external links in a container"  |
| `alias`            | the context's name                                                                                                   |
| `profileDir`       | the `--user-data-dir` its Claude Desktop runs with; empty for the default profile                                    |
| `firefoxContainer` | the container its links open in; no container: links go to `browser` unchanged                                       |
| `firefoxColor`, `firefoxIcon` | optional; No Mix-up applies them to the container when Firefox starts                                     |

## `claude://` links

When the router receives a `claude://` link (the end of a sign-in), it hands it
to `Launch-ClaudeContext.ps1` (the context that started the sign-in less than
10 minutes ago) or `Complete-ClaudeSignIn.ps1` (asks which context). These
scripts belong to a multi-context launcher and are not part of this
repository: without them, the link is refused and logged.

## Privacy

- The log (`state\router.log`, capped at 1 MB) keeps the scheme, host and path
  of each link: never its parameters, signature or tokens.
- No network access: the router only reads `contexts.json`, its key, and the
  list of processes.

## Uninstall

```powershell
.\Unregister-ContextLinkRouter.ps1
```

It removes the browser declaration and the native host, then opens **Default
apps** to choose Firefox again. Delete the folder afterwards.

## Develop

```powershell
.\build.ps1
```

```powershell
.\tests\Test-Router.ps1
```

`build.ps1` compiles with the `csc` of the .NET Framework that ships with
Windows: no SDK, no Visual Studio. The tests compile into a temporary folder,
with their own `contexts.json` and key, and exercise the native host
(`contexts`, `verify`: valid, tampered, expired and undeclared links) and the
pass-through of links that do not come from Claude Desktop.
`CONTEXT_ROUTER_DRYRUN=1` writes the built link to `state\dryrun-last.txt`
instead of opening it.

Scripts and source stay ASCII: Windows PowerShell 5.1 reads a UTF-8 file
without BOM as ANSI. The CI checks it.

Pushing a `v<version>` tag publishes a release with the zip and its SHA256.

## Licence

[MIT](LICENSE)
