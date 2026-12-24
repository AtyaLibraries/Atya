# Atya Governance CodeQuality

Reusable NuGet package for centralized .NET analyzer, StyleCop, and C# style policy across Atya repositories.

## Usage

```xml
<PackageReference Include="Atya.Governance.CodeQuality" Version="1.1.0" PrivateAssets="all" />
```

Use the repository `.editorconfig` with the package for formatting/editor behavior. The NuGet package carries the build-time analyzer policy through `buildTransitive`.

## Charter

`Atya.Governance.CodeQuality` is **the Atya style and analyzer severity baseline**, delivered as a packed analyzer product. It is not a general policy engine.

- **In scope:** the StyleCop analyzers (a package dependency whose analyzer assets flow to the consumer, so consumers need no `StyleCop.Analyzers` reference; one that already has one gets a single copy at the higher version), a small set of selected `.NET` analyzer severities (CA and IDE rules), `stylecop.json`, and the global analyzer config that applies them.
- **Out of scope:** formatting (`dotnet format` and `.editorconfig` own it), security and dependency policy (the dependency matrix, NuGet audit and CodeQL own them), and anything that needs a custom analyzer. A rule that cannot be expressed as a severity belongs in a different package.
- **Severity ladder:** a rule is added as `suggestion`, promoted to `warning` once the fleet is clean, and an `error` only through a consumer's own `.editorconfig` or `TreatWarningsAsErrors`. The package never sets a rule to `error`, and a new rule never ships as `warning` before its suggestion phase, so adopting a release can never break a consumer's build. Repository `.editorconfig` files win over the package (`global_level = 50`).
- **Async (ATYA-025):** `CA2007` (`ConfigureAwait`) ships as a `suggestion`. It targets library code; the analyzer skips console and web hosts by default, and a team that wants it enforced sets `dotnet_diagnostic.CA2007.severity = warning` in its own `.editorconfig`.
- **Verified as packed:** the tests pack the nupkg and build a C# 14 consumer from it (extension members, `field`, null-conditional assignment) and assert that no `AD0001` analyzer crash appears, that the consumer's project has no `NoWarn`, that the shipped severities are the documented ones (a StyleCop rule as `warning`, `CA2007` as `note`), and that nothing is an error.

## Build

```powershell
dotnet restore .\CodeQuality.sln --verbosity minimal
dotnet build .\CodeQuality.sln --configuration Release --no-restore --verbosity minimal
dotnet pack .\src\CodeQuality\CodeQuality.csproj --configuration Release --no-build --verbosity minimal
```

## Publishing

Packages are published to nuget.org by pushing a release tag such as `v1.1.0`.

The tag workflow dispatches to the central `AtyaLibraries/publisher` repository, which publishes through the configured NuGet trusted-publishing policy. No per-repository NuGet API key is required.

NuGet package versions are immutable. Update the package `<Version>` in `src/CodeQuality/CodeQuality.csproj` before merging a release change, otherwise nuget.org will reject the already-published version.

## Layout

- `src/CodeQuality` - NuGet package project and packaged analyzer configuration.
- `samples/CodeQuality.Sample.Console` - sample consumer project.
- `src/CodeQuality/CODING_STYLE.md` - policy reference.
- `LOCAL_NUGET.md` - local feed workflow for pre-publish testing.
