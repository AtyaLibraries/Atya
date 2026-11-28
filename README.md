# Atya

The Atya .NET libraries: independently versioned NuGet packages, project templates and the shared `Atya.Build.Sdk`, in one repository ([ADR-14](https://github.com/AtyaLibraries/Atya.Roadmap/blob/main/docs/ADR-14-library-monorepo.md), [ADR-13](https://github.com/AtyaLibraries/Atya.Roadmap/blob/main/docs/ADR-13-single-main-branch.md)).

## Packages

Every package lives in `packages/<Family>/<Name>/` (the family is the area in the package id, as in `Atya.<Area>.<Name>`), keeps its own version and has its own release tag `<PackageId>/v<SemVer>`.

| Package | Folder | NuGet |
|---|---|---|
| `Atya.Application.Idempotency` | [`packages/Application/Idempotency`](packages/Application/Idempotency) | [![NuGet](https://img.shields.io/nuget/v/Atya.Application.Idempotency)](https://www.nuget.org/packages/Atya.Application.Idempotency) |
| `Atya.Application.Mediator` | [`packages/Application/Mediator`](packages/Application/Mediator) | [![NuGet](https://img.shields.io/nuget/v/Atya.Application.Mediator)](https://www.nuget.org/packages/Atya.Application.Mediator) |
| `Atya.Build.Sdk` | [`packages/Build/Atya.Build.Sdk`](packages/Build/Atya.Build.Sdk) | [![NuGet](https://img.shields.io/nuget/v/Atya.Build.Sdk)](https://www.nuget.org/packages/Atya.Build.Sdk) |
| `Atya.Data.Pagination` | [`packages/Data/Pagination`](packages/Data/Pagination) | [![NuGet](https://img.shields.io/nuget/v/Atya.Data.Pagination)](https://www.nuget.org/packages/Atya.Data.Pagination) |
| `Atya.Diagnostics.Logging` | [`packages/Diagnostics/Logging`](packages/Diagnostics/Logging) | [![NuGet](https://img.shields.io/nuget/v/Atya.Diagnostics.Logging)](https://www.nuget.org/packages/Atya.Diagnostics.Logging) |
| `Atya.Diagnostics.Metrics` | [`packages/Diagnostics/Metrics`](packages/Diagnostics/Metrics) | [![NuGet](https://img.shields.io/nuget/v/Atya.Diagnostics.Metrics)](https://www.nuget.org/packages/Atya.Diagnostics.Metrics) |
| `Atya.Diagnostics.Observation` | [`packages/Diagnostics/Observation`](packages/Diagnostics/Observation) | [![NuGet](https://img.shields.io/nuget/v/Atya.Diagnostics.Observation)](https://www.nuget.org/packages/Atya.Diagnostics.Observation) |
| `Atya.Diagnostics.OpenTelemetry` | [`packages/Diagnostics/OpenTelemetry`](packages/Diagnostics/OpenTelemetry) | [![NuGet](https://img.shields.io/nuget/v/Atya.Diagnostics.OpenTelemetry)](https://www.nuget.org/packages/Atya.Diagnostics.OpenTelemetry) |
| `Atya.Diagnostics.Tracing` | [`packages/Diagnostics/Tracing`](packages/Diagnostics/Tracing) | [![NuGet](https://img.shields.io/nuget/v/Atya.Diagnostics.Tracing)](https://www.nuget.org/packages/Atya.Diagnostics.Tracing) |
| `Atya.Errors.Exceptions` | [`packages/Errors/Exceptions`](packages/Errors/Exceptions) | [![NuGet](https://img.shields.io/nuget/v/Atya.Errors.Exceptions)](https://www.nuget.org/packages/Atya.Errors.Exceptions) |
| `Atya.Errors.ProblemDetails` | [`packages/Errors/ProblemDetails`](packages/Errors/ProblemDetails) | [![NuGet](https://img.shields.io/nuget/v/Atya.Errors.ProblemDetails)](https://www.nuget.org/packages/Atya.Errors.ProblemDetails) |
| `Atya.Errors.Validation` | [`packages/Errors/Validation`](packages/Errors/Validation) | [![NuGet](https://img.shields.io/nuget/v/Atya.Errors.Validation)](https://www.nuget.org/packages/Atya.Errors.Validation) |
| `Atya.Foundation.Abstractions` | [`packages/Foundation/Abstractions`](packages/Foundation/Abstractions) | [![NuGet](https://img.shields.io/nuget/v/Atya.Foundation.Abstractions)](https://www.nuget.org/packages/Atya.Foundation.Abstractions) |
| `Atya.Foundation.Guards` | [`packages/Foundation/Guards`](packages/Foundation/Guards) | [![NuGet](https://img.shields.io/nuget/v/Atya.Foundation.Guards)](https://www.nuget.org/packages/Atya.Foundation.Guards) |
| `Atya.Foundation.Primitives` | [`packages/Foundation/Primitives`](packages/Foundation/Primitives) | [![NuGet](https://img.shields.io/nuget/v/Atya.Foundation.Primitives)](https://www.nuget.org/packages/Atya.Foundation.Primitives) |
| `Atya.Foundation.Results` | [`packages/Foundation/Results`](packages/Foundation/Results) | [![NuGet](https://img.shields.io/nuget/v/Atya.Foundation.Results)](https://www.nuget.org/packages/Atya.Foundation.Results) |
| `Atya.Foundation.Serialization` | [`packages/Foundation/Serialization`](packages/Foundation/Serialization) | [![NuGet](https://img.shields.io/nuget/v/Atya.Foundation.Serialization)](https://www.nuget.org/packages/Atya.Foundation.Serialization) |
| `Atya.Governance.CodeQuality` | [`packages/Governance/CodeQuality`](packages/Governance/CodeQuality) | [![NuGet](https://img.shields.io/nuget/v/Atya.Governance.CodeQuality)](https://www.nuget.org/packages/Atya.Governance.CodeQuality) |
| `Atya.Governance.Testing` | [`packages/Governance/Testing`](packages/Governance/Testing) | [![NuGet](https://img.shields.io/nuget/v/Atya.Governance.Testing)](https://www.nuget.org/packages/Atya.Governance.Testing) |
| `Atya.Hosting.BackgroundServices` | [`packages/Hosting/BackgroundServices`](packages/Hosting/BackgroundServices) | [![NuGet](https://img.shields.io/nuget/v/Atya.Hosting.BackgroundServices)](https://www.nuget.org/packages/Atya.Hosting.BackgroundServices) |
| `Atya.Http.Client` | [`packages/Http/Client`](packages/Http/Client) | [![NuGet](https://img.shields.io/nuget/v/Atya.Http.Client)](https://www.nuget.org/packages/Atya.Http.Client) |
| `Atya.Messaging.Abstractions` | [`packages/Messaging/Abstractions`](packages/Messaging/Abstractions) | [![NuGet](https://img.shields.io/nuget/v/Atya.Messaging.Abstractions)](https://www.nuget.org/packages/Atya.Messaging.Abstractions) |
| `Atya.Messaging.InMemory` | [`packages/Messaging/InMemory`](packages/Messaging/InMemory) | [![NuGet](https://img.shields.io/nuget/v/Atya.Messaging.InMemory)](https://www.nuget.org/packages/Atya.Messaging.InMemory) |
| `Atya.Messaging.Outbox` | [`packages/Messaging/Outbox`](packages/Messaging/Outbox) | [![NuGet](https://img.shields.io/nuget/v/Atya.Messaging.Outbox)](https://www.nuget.org/packages/Atya.Messaging.Outbox) |
| `Atya.Templates.NuGetPackage` | [`packages/Atya.Templates.NuGetPackage`](packages/Atya.Templates.NuGetPackage) | [![NuGet](https://img.shields.io/nuget/v/Atya.Templates.NuGetPackage)](https://www.nuget.org/packages/Atya.Templates.NuGetPackage) |
| `Atya.Templates.UiAutomation` | [`packages/Atya.Templates.UiAutomation`](packages/Atya.Templates.UiAutomation) | [![NuGet](https://img.shields.io/nuget/v/Atya.Templates.UiAutomation)](https://www.nuget.org/packages/Atya.Templates.UiAutomation) |
| `Atya.Tooling.Cli` | [`packages/Tooling/Cli`](packages/Tooling/Cli) | [![NuGet](https://img.shields.io/nuget/v/Atya.Tooling.Cli)](https://www.nuget.org/packages/Atya.Tooling.Cli) |
| `Atya.Web.HealthChecks` | [`packages/Web/HealthChecks`](packages/Web/HealthChecks) | [![NuGet](https://img.shields.io/nuget/v/Atya.Web.HealthChecks)](https://www.nuget.org/packages/Atya.Web.HealthChecks) |
| `Atya.Web.Middleware` | [`packages/Web/Middleware`](packages/Web/Middleware) | [![NuGet](https://img.shields.io/nuget/v/Atya.Web.Middleware)](https://www.nuget.org/packages/Atya.Web.Middleware) |

## Working in this repository

- One branch, `main`. Work lands through pull requests; every pull request builds, tests and packs all packages (`.github/workflows/ci.yml`).
- `Atya.slnx` is the solution for all library packages. `global.json` pins the SDK and `Atya.Build.Sdk`; `Directory.Packages.props` holds one version per dependency.
- Packages depend on each other through published package versions, never project references, so a release of one package cannot silently depend on unreleased code of another.
- The two template packages and `Atya.Build.Sdk` keep their own build files where those files are template or test-fixture content.

## Opening one package

`Atya.slnx` holds every library package. To work on a single package, open its solution filter instead,
`packages/<Family>/<Name>/<Name>.slnf` (for example `packages/Foundation/Guards/Guards.slnf`). A filter loads only that package's
source, test, sample and benchmark projects; the two template packages have a filter over their own `.sln` file.

- **Visual Studio 2022 17.13 or later:** File > Open > Project/Solution, choose the `.slnf`.
- **JetBrains Rider:** open the `.slnf` file as a solution.
- **VS Code with C# Dev Kit:** open the repository folder and pick the `.slnf` through "Open Solution".
- **Command line:** `dotnet build packages/Foundation/Guards/Guards.slnf`

CI builds every filter and fails when a filter and its solution disagree (`eng/Test-SolutionFilters.ps1`), so add a
new project to both `Atya.slnx` and its package's `.slnf`.

## Releasing a package

1. Merge the change to `main` and make sure CI is green.
2. Tag the commit with an annotated tag `<PackageId>/v<SemVer>`, for example `Atya.Foundation.Guards/v1.2.0`. Never move or delete a release tag.
3. Run the central publisher (`AtyaLibraries/publisher`, `publish.yml`) with `repository=AtyaLibraries/Atya` and the tag as `ref`, plus the solution and package project paths of that package (see the publisher RUNBOOK). The publisher requires the tag prefix to equal the package id inside the `.nupkg`.

The exact publisher inputs for every package are in [docs/RELEASING.md](docs/RELEASING.md). Nothing in this repository publishes to NuGet.

## License

[MIT](LICENSE) unless a package folder carries its own `LICENSE`.
