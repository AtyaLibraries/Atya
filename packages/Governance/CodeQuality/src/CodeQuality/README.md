# CodeQuality

Reusable NuGet package for centralized code-quality policy across Atya repositories.

## Installation

```bash
dotnet add package Atya.Governance.CodeQuality
```

Projects built with `Atya.Build.Sdk` receive the package automatically, so they need no reference of their own.

## Quick Start

Reference the package from a consuming project. This is the complete setup; the packed-consumer tests build exactly this project file from the packed `.nupkg` (`README_QuickStart_BuildsFromThePackedPackage`):

<!-- consumer-setup -->
```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Atya.Governance.CodeQuality" Version="<latest-stable>" PrivateAssets="all" />
  </ItemGroup>
</Project>
```

The package uses `buildTransitive`, so the analyzer policy flows automatically into projects that reference it: StyleCop violations now appear as build warnings and `CA2007` as a suggestion. There is no C# to write, so this README has no compiled C# snippet; the check above is its equivalent.

Use the shared repository `.editorconfig` alongside this package for formatting/editor behavior. If the same analyzer key is defined in both `.editorconfig` and this package's global analyzer config, the repository `.editorconfig` wins.

## Purpose

This package provides one shared place for analyzer and coding-style configuration. Projects that reference it receive the same .NET analyzer settings, StyleCop settings, and selected StyleCop analyzer assemblies.

The package is intentionally explicit: it enables the analyzer rules documented by this policy, but it does not force broad `AnalysisMode` presets or XML documentation generation on consuming projects.

## Contents

- `buildTransitive/Atya.Governance.CodeQuality.props`
  - Enables SDK analyzers and wires shared config files into consuming projects.
- `buildTransitive/Atya.Governance.CodeQuality.globalconfig`
  - Shared analyzer severities, naming rules, and code-style policy.
- `buildTransitive/stylecop.json`
  - StyleCop-specific behavior, such as using placement and ordering behavior.
- A dependency on `StyleCop.Analyzers` (no assembly is bundled: the package is content only, as the central publisher requires). Its analyzer and build assets flow to the consumer.
- `docs/CODING_STYLE.md`
  - Shared coding-style documentation.

## Charter

`Atya.Governance.CodeQuality` is **the Atya style and analyzer severity baseline**, delivered as a packed analyzer product. It is not a general policy engine.

- **In scope:** the StyleCop analyzers (a package dependency whose analyzer assets flow to the consumer, so consumers need no `StyleCop.Analyzers` reference; one that already has one gets a single copy at the higher version), a small set of selected `.NET` analyzer severities (CA and IDE rules), `stylecop.json`, and the global analyzer config that applies them.
- **Out of scope:** formatting (`dotnet format` and `.editorconfig` own it), security and dependency policy (the dependency matrix, NuGet audit and CodeQL own them), and anything that needs a custom analyzer. A rule that cannot be expressed as a severity belongs in a different package.
- **Severity ladder:** a rule is added as `suggestion`, promoted to `warning` once the fleet is clean, and an `error` only through a consumer's own `.editorconfig` or `TreatWarningsAsErrors`. The package never sets a rule to `error`, and a new rule never ships as `warning` before its suggestion phase, so adopting a release can never break a consumer's build. Repository `.editorconfig` files win over the package (`global_level = 50`).
- **Async (ATYA-025):** `CA2007` (`ConfigureAwait`) ships as a `suggestion`. It targets library code; the analyzer skips console and web hosts by default, and a team that wants it enforced sets `dotnet_diagnostic.CA2007.severity = warning` in its own `.editorconfig`.
- **Verified as packed:** the tests pack the nupkg and build a C# 14 consumer from it (extension members, `field`, null-conditional assignment) and assert that no `AD0001` analyzer crash appears, that the consumer's project has no `NoWarn`, that the shipped severities are the documented ones (a StyleCop rule as `warning`, `CA2007` as `note`), and that nothing is an error.

## Versions

- **1.2.1** is the first release with the `CA2007` suggestion, the packed-consumer fixtures and the charter, and the first in which `StyleCop.Analyzers` is a package dependency instead of bundled assemblies.
- **1.2.0 was never published.** Its release was rejected by the central publisher (the package bundled the StyleCop assemblies, which a content-only package may not). The tag `Atya.Governance.CodeQuality/v1.2.0` exists in the repository and is never moved or reused; `1.1.0` is the previous published version and the API baseline.

## Policy scope

The package currently enforces:

- selected .NET analyzer/code-style rules, such as `nameof(...)`, unnecessary `this.`, predefined type keywords, readonly fields, and unused suppressions;
- selected StyleCop rules for using placement/order, member/modifier ordering, braces/blank lines, accessibility modifiers, and naming;
- private/internal field prefixes (`_camelCase`, `s_camelCase`) through .NET naming rules.

The package does not enforce StyleCop XML documentation/file-header rules by default.

## Local development

When testing the package from this repository with a `ProjectReference` or a direct `.props` import, remember that this is not the same as consuming the packed NuGet package. A project reference does not import the package's `buildTransitive` content, but it does flow the `StyleCop.Analyzers` dependency's analyzers to the referencing project (this repository's own tests drop them with a target for that reason).

For local analyzer demos, either:

- reference the packed `.nupkg`, or
- add `StyleCop.Analyzers` directly to the sample project.

The shared `stylecop.json` file should still come from `buildTransitive/Atya.Governance.CodeQuality.props`.

To compile the intentionally wrong sample files and inspect diagnostics:

```bash
dotnet build samples/CodeQuality.Sample.Console/CodeQuality.Sample.Console.csproj -p:EnableWrongStyleExamples=true
```

## Pack

```bash
dotnet pack -c Release
```

## Error Codes

This package defines no `Result` error codes. What it sets are diagnostic severities, and they are the contract: StyleCop rules configured as `warning` stay warnings, `CA2007` is a `suggestion` (`note`), and no rule is ever shipped as `error`. A consumer that wants a rule stricter sets it in its own `.editorconfig`, which wins over the package (`global_level = 50`).

## Why These Dependencies

- `StyleCop.Analyzers` supplies the analyzer assemblies the shared config tunes. It is a real package dependency, not bundled DLLs, because the central publisher only accepts content-only packages here. A consumer that already references `StyleCop.Analyzers` gets one copy, at the higher version.

The package has no dependency on a .NET analyzer package: the `CA` and `IDE` rules come from the SDK's own analyzers, which the shipped props enable.

## Links

- [NuGet package](https://www.nuget.org/packages/Atya.Governance.CodeQuality)
- [Source repository](https://github.com/AtyaLibraries/Atya/tree/main/packages/Governance/CodeQuality)
- [Atya Libraries](https://github.com/AtyaLibraries)
