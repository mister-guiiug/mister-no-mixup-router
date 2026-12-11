# Maintenance de No Mix-up Router

[Read in English](MAINTAINING.md)

## Publier une version

1. Mettre `<Version>` à jour dans [`src/ContextLinkRouter.csproj`](../src/ContextLinkRouter.csproj)
   (l'étiquette la remplace à la compilation, mais le fichier reste la référence).
2. Étiqueter et pousser : `git tag v1.2.0` puis `git push origin v1.2.0`.
3. [`version.yml`](../.github/workflows/version.yml) compile l'exe NativeAOT sur un
   runneur hébergé par GitHub, passe les tests dessus, le fait signer par SignPath
   si c'est configuré (plus bas), atteste sa provenance et publie la version :
   l'exe seul, le zip et `SHA256SUMS`.

## Signature du code

Les antivirus et SmartScreen font confiance à un binaire selon sa signature et
sa réputation. Depuis 2024, même un certificat EV ne donne plus de réputation
SmartScreen immédiate : elle se construit au fil des téléchargements sans
incident, sous le même éditeur
([Microsoft](https://learn.microsoft.com/fr-fr/windows/apps/package-and-deploy/smartscreen-reputation)).

| Option | Pour ce projet |
| --- | --- |
| [SignPath Foundation](https://signpath.org/) | **Retenue.** Gratuite pour les projets sous licence OSI, signe depuis GitHub Actions. Le certificat porte « SignPath Foundation » comme éditeur. |
| [Azure Artifact Signing](https://learn.microsoft.com/fr-fr/azure/artifact-signing/quickstart) | Fermée aux particuliers hors États-Unis et Canada ; dans l'UE, organisations seulement. |
| [Certum Open Source Code Signing](https://shop.certum.eu/open-source-code-signing-on-simplysign.html) | Solution de repli : certificat à ton nom (environ 49 € par an en version cloud), mais avec des codes venus d'une application mobile : signature à la main à chaque version, pas dans la CI. |

### SignPath, ce qui est déjà en place

- Compilation uniquement sur des runneurs hébergés par GitHub (SignPath vérifie
  l'origine de la compilation).
- Nom du produit et version dans l'exe (`Product`, `Version` du `.csproj`).
- La section « Signature du code » des README (rôles, vie privée).
- L'étape de signature de `version.yml`, sautée tant que `SIGNPATH_ORGANIZATION_ID`
  n'est pas défini.

### SignPath, ce que seul le mainteneur peut faire

1. Activer la double authentification sur GitHub (et plus tard sur SignPath).
2. Candidater sur [signpath.org/apply](https://signpath.org/apply) avec ce dépôt.
   Leurs [conditions](https://signpath.org/terms) demandent un projet maintenu,
   déjà publié sous la forme à signer, compilé de façon vérifiable, avec une
   réputation qu'ils jugent eux-mêmes : publier d'abord quelques versions non
   signées.
3. Une fois accepté, dans SignPath : ajouter au projet le système de compilation
   de confiance GitHub.com prédéfini, créer un utilisateur soumetteur et son jeton
   d'API.
4. Dans les réglages de ce dépôt (Secrets and variables, Actions) :
   - secret `SIGNPATH_API_TOKEN` ;
   - variables `SIGNPATH_ORGANIZATION_ID`, `SIGNPATH_PROJECT_SLUG`,
     `SIGNPATH_POLICY_SLUG`.
5. Remplacer le premier paragraphe de la section signature des README par la
   mention de SignPath : « Free code signing provided by SignPath.io, certificate
   by SignPath Foundation ».
6. À chaque version, approuver la demande de signature dans SignPath (le workflow
   attend jusqu'à une heure).

## Si un antivirus signale l'exe

Soumettre le fichier à Microsoft en tant que développeur, catégorie « détecté à
tort », avec le lien vers ce dépôt et vers l'attestation de la version :
[microsoft.com/en-us/wdsi/filesubmission](https://www.microsoft.com/en-us/wdsi/filesubmission).

## Tests et CI

- [`ci.yml`](../.github/workflows/ci.yml) : compilation NativeAOT, tests en boîte
  noire sur cet exe, paquet gardé en artefact.
- [`codeql.yml`](../.github/workflows/codeql.yml) : analyse statique C#.
- [`no-ai-attribution.yml`](../.github/workflows/no-ai-attribution.yml) : pull
  requests sans signature d'assistant (règle de tout le compte).
