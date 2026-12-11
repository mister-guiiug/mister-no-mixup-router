# Maintaining No Mix-up Router

[Lire en français](MAINTENANCE.fr.md)

## Release

1. Set `<Version>` in [`src/ContextLinkRouter.csproj`](../src/ContextLinkRouter.csproj)
   (the tag overrides it at build time, but the file stays the reference).
2. Tag and push: `git tag v1.2.0` then `git push origin v1.2.0`.
3. [`version.yml`](../.github/workflows/version.yml) builds the NativeAOT exe on a
   GitHub-hosted runner, runs the tests on it, signs it through SignPath if
   configured (below), attests its provenance, and publishes the release: the exe
   alone, the zip and `SHA256SUMS`.

## Code signing

Antivirus software and SmartScreen trust a binary through its signature and its
reputation. Since 2024, even EV certificates no longer give instant SmartScreen
reputation: it builds up with clean downloads under the same publisher
([Microsoft](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/smartscreen-reputation)).

| Option | For this project |
| --- | --- |
| [SignPath Foundation](https://signpath.org/) | **Chosen.** Free for OSI-licensed projects, signs from GitHub Actions. The certificate names "SignPath Foundation" as publisher. |
| [Azure Artifact Signing](https://learn.microsoft.com/en-us/azure/artifact-signing/quickstart) | Not open to individuals outside the United States and Canada; organisations only in the EU. |
| [Certum Open Source Code Signing](https://shop.certum.eu/open-source-code-signing-on-simplysign.html) | Fallback: certificate in your own name (about €49 a year in the cloud version), but codes from a phone app: signing by hand at release time, not in CI. |

### SignPath, what is already in place

- Builds only on GitHub-hosted runners (SignPath checks the origin of the build).
- Product name and version in the exe (`Product`, `Version` in the `.csproj`).
- The "Code signing policy" section of the READMEs (roles, privacy).
- The signing step of `version.yml`, skipped as long as `SIGNPATH_ORGANIZATION_ID`
  is not set.

### SignPath, what only the maintainer can do

1. Turn on two-factor authentication on GitHub (and later on SignPath).
2. Apply at [signpath.org/apply](https://signpath.org/apply) with this repository.
   Their [terms](https://signpath.org/terms) ask for an actively maintained
   project, already released in the form to be signed, built in a verifiable way,
   with a reputation they assess themselves: publish a few unsigned releases first.
3. Once accepted, in SignPath: add the predefined GitHub.com trusted build system
   to the project, create a submitter user and its API token.
4. In this repository's settings (Secrets and variables, Actions):
   - secret `SIGNPATH_API_TOKEN`;
   - variables `SIGNPATH_ORGANIZATION_ID`, `SIGNPATH_PROJECT_SLUG`,
     `SIGNPATH_POLICY_SLUG`.
5. Replace the first paragraph of the READMEs' code signing section with
   SignPath's notice: "Free code signing provided by SignPath.io, certificate by
   SignPath Foundation".
6. For each release, approve the signing request in SignPath (the workflow waits
   up to an hour).

## If an antivirus flags the exe

Submit the file to Microsoft as a software developer, category "incorrectly
detected", with a link to this repository and to the release attestation:
[microsoft.com/en-us/wdsi/filesubmission](https://www.microsoft.com/en-us/wdsi/filesubmission).

## Tests and CI

- [`ci.yml`](../.github/workflows/ci.yml): NativeAOT build, black-box tests on that
  exe, package kept as an artifact.
- [`codeql.yml`](../.github/workflows/codeql.yml): C# static analysis.
- [`no-ai-attribution.yml`](../.github/workflows/no-ai-attribution.yml): pull
  requests without assistant signatures (rule of the whole account).
