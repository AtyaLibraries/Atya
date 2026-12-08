# Releasing a package

Every package in this repository is released on its own (ADR-14). The flow is the same for all of them (ADR-13):

1. Merge the change to `main` through a pull request and make sure CI is green.
2. Check that every internal `Atya.*` dependency is already published at the version in `Directory.Packages.props`, and that `PackageValidationBaselineVersion` in the package project equals the latest published stable version.
3. Create an annotated tag `<PackageId>/v<SemVer>` on the `main` commit and push it. Never move or delete a release tag.

   ```powershell
   git tag -a Atya.Foundation.Guards/v1.2.0 -m "Atya.Foundation.Guards 1.2.0" <commit>
   git push origin Atya.Foundation.Guards/v1.2.0
   ```

4. Run the central publisher. Pushing a tag publishes nothing.

   ```powershell
   gh workflow run publish.yml --repo AtyaLibraries/publisher `
     -f repository=AtyaLibraries/Atya -f ref=Atya.Foundation.Guards/v1.2.0 `
     -f solution=packages/Foundation/Guards/src/Guards/Guards.csproj -f package_project=packages/Foundation/Guards/src/Guards/Guards.csproj
   ```

   The publisher requires the tag prefix to equal the package id inside the `.nupkg`, so a tag for one package can never publish another. Paths are repository-relative and must not start with `./`.
5. Verify the version on nuget.org and the sealed release bundle and attestation of the run.
6. Bump `PackageValidationBaselineVersion` in the package project to the new version through a pull request.

## Inputs per package

Library packages use the package project as both `solution` and `package_project`:

| Package id | `solution` and `package_project` |
|---|---|
| `Atya.Application.Idempotency` | `packages/Application/Idempotency/src/Idempotency/Idempotency.csproj` |
| `Atya.Application.Idempotency.PostgreSql` | `packages/Application/Idempotency.PostgreSql/src/Idempotency.PostgreSql/Idempotency.PostgreSql.csproj` |
| `Atya.Application.Mediator` | `packages/Application/Mediator/src/Mediator/Mediator.csproj` |
| `Atya.Data.Pagination` | `packages/Data/Pagination/src/Pagination/Pagination.csproj` |
| `Atya.Diagnostics.Logging` | `packages/Diagnostics/Logging/src/Logging/Logging.csproj` |
| `Atya.Diagnostics.Metrics` | `packages/Diagnostics/Metrics/src/Metrics/Metrics.csproj` |
| `Atya.Diagnostics.Observation` | `packages/Diagnostics/Observation/src/Observation/Observation.csproj` |
| `Atya.Diagnostics.OpenTelemetry` | `packages/Diagnostics/OpenTelemetry/src/OpenTelemetry/OpenTelemetry.csproj` |
| `Atya.Diagnostics.Tracing` | `packages/Diagnostics/Tracing/src/Tracing/Tracing.csproj` |
| `Atya.Errors.Exceptions` | `packages/Errors/Exceptions/src/Exceptions/Exceptions.csproj` |
| `Atya.Errors.ProblemDetails` | `packages/Errors/ProblemDetails/src/ProblemDetails/ProblemDetails.csproj` |
| `Atya.Errors.Validation` | `packages/Errors/Validation/src/Validation/Validation.csproj` |
| `Atya.Foundation.Abstractions` | `packages/Foundation/Abstractions/src/Abstractions/Abstractions.csproj` |
| `Atya.Foundation.Guards` | `packages/Foundation/Guards/src/Guards/Guards.csproj` |
| `Atya.Foundation.Primitives` | `packages/Foundation/Primitives/src/Primitives/Primitives.csproj` |
| `Atya.Foundation.Results` | `packages/Foundation/Results/src/Results/Results.csproj` |
| `Atya.Foundation.Serialization` | `packages/Foundation/Serialization/src/Serialization/Serialization.csproj` |
| `Atya.Governance.CodeQuality` | `packages/Governance/CodeQuality/src/CodeQuality/CodeQuality.csproj` |
| `Atya.Governance.Testing` | `packages/Governance/Testing/src/Testing/Testing.csproj` |
| `Atya.Hosting.BackgroundServices` | `packages/Hosting/BackgroundServices/src/BackgroundServices/BackgroundServices.csproj` |
| `Atya.Http.Client` | `packages/Http/Client/src/Client/Client.csproj` |
| `Atya.Messaging.Abstractions` | `packages/Messaging/Abstractions/src/Abstractions/Abstractions.csproj` |
| `Atya.Messaging.InMemory` | `packages/Messaging/InMemory/src/InMemory/InMemory.csproj` |
| `Atya.Messaging.Outbox` | `packages/Messaging/Outbox/src/Outbox/Outbox.csproj` |
| `Atya.Messaging.Outbox.PostgreSql` | `packages/Messaging/Outbox.PostgreSql/src/Outbox.PostgreSql/Outbox.PostgreSql.csproj` |
| `Atya.Tooling.Cli` | `packages/Tooling/Cli/src/Cli/Cli.csproj` |
| `Atya.Web.HealthChecks` | `packages/Web/HealthChecks/src/HealthChecks/HealthChecks.csproj` |
| `Atya.Web.Middleware` | `packages/Web/Middleware/src/Middleware/Middleware.csproj` |

The content-only package `Atya.Build.Sdk` (no binary, `symbols: none`) uses the same two inputs:

| Package id | `solution` and `package_project` |
|---|---|
| `Atya.Build.Sdk` | `packages/Build/Atya.Build.Sdk/src/Atya.Build.Sdk.csproj` |

The publisher builds from the tag with the root `global.json`. See the publisher `docs/RUNBOOK.md` for the full list of inputs and failure handling.
