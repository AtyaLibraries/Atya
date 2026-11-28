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
     -f solution=packages/Guards/src/Guards/Guards.csproj -f package_project=packages/Guards/src/Guards/Guards.csproj
   ```

   The publisher requires the tag prefix to equal the package id inside the `.nupkg`, so a tag for one package can never publish another. Paths are repository-relative and must not start with `./`.
5. Verify the version on nuget.org and the sealed release bundle and attestation of the run.
6. Bump `PackageValidationBaselineVersion` in the package project to the new version through a pull request.

## Inputs per package

Library packages use the package project as both `solution` and `package_project`:

| Package id | `solution` and `package_project` |
|---|---|
| `Atya.Application.Idempotency` | `packages/Idempotency/src/Idempotency/Idempotency.csproj` |
| `Atya.Application.Mediator` | `packages/Mediator/src/Mediator/Mediator.csproj` |
| `Atya.Data.Pagination` | `packages/Pagination/src/Pagination/Pagination.csproj` |
| `Atya.Diagnostics.Logging` | `packages/Logging/src/Logging/Logging.csproj` |
| `Atya.Diagnostics.Metrics` | `packages/Metrics/src/Metrics/Metrics.csproj` |
| `Atya.Diagnostics.Observation` | `packages/Observation/src/Observation/Observation.csproj` |
| `Atya.Diagnostics.OpenTelemetry` | `packages/OpenTelemetry/src/OpenTelemetry/OpenTelemetry.csproj` |
| `Atya.Diagnostics.Tracing` | `packages/Tracing/src/Tracing/Tracing.csproj` |
| `Atya.Errors.Exceptions` | `packages/Exceptions/src/Exceptions/Exceptions.csproj` |
| `Atya.Errors.ProblemDetails` | `packages/ProblemDetails/src/ProblemDetails/ProblemDetails.csproj` |
| `Atya.Errors.Validation` | `packages/Validation/src/Validation/Validation.csproj` |
| `Atya.Foundation.Abstractions` | `packages/Abstractions/src/Abstractions/Abstractions.csproj` |
| `Atya.Foundation.Guards` | `packages/Guards/src/Guards/Guards.csproj` |
| `Atya.Foundation.Primitives` | `packages/Primitives/src/Primitives/Primitives.csproj` |
| `Atya.Foundation.Results` | `packages/Results/src/Results/Results.csproj` |
| `Atya.Foundation.Serialization` | `packages/Serialization/src/Serialization/Serialization.csproj` |
| `Atya.Governance.CodeQuality` | `packages/CodeQuality/src/CodeQuality/CodeQuality.csproj` |
| `Atya.Governance.Testing` | `packages/Testing/src/Testing/Testing.csproj` |
| `Atya.Hosting.BackgroundServices` | `packages/BackgroundServices/src/BackgroundServices/BackgroundServices.csproj` |
| `Atya.Http.Client` | `packages/Client/src/Client/Client.csproj` |
| `Atya.Messaging.Abstractions` | `packages/Messaging.Abstractions/src/Abstractions/Abstractions.csproj` |
| `Atya.Messaging.InMemory` | `packages/Messaging.InMemory/src/InMemory/InMemory.csproj` |
| `Atya.Messaging.Outbox` | `packages/Messaging.Outbox/src/Outbox/Outbox.csproj` |
| `Atya.Tooling.Cli` | `packages/Cli/src/Cli/Cli.csproj` |
| `Atya.Web.HealthChecks` | `packages/HealthChecks/src/HealthChecks/HealthChecks.csproj` |
| `Atya.Web.Middleware` | `packages/Middleware/src/Middleware/Middleware.csproj` |

Content-only packages (no binary, `symbols: none`) use the same two inputs:

| Package id | `solution` and `package_project` |
|---|---|
| `Atya.Build.Sdk` | `packages/Atya.Build.Sdk/src/Atya.Build.Sdk.csproj` |
| `Atya.Templates.NuGetPackage` | `packages/Atya.Templates.NuGetPackage/Atya.Templates.NuGetPackage.csproj` |
| `Atya.Templates.UiAutomation` | `packages/Atya.Templates.UiAutomation/Atya.Templates.UiAutomation.csproj` |

The publisher builds from the tag with the root `global.json`. See the publisher `docs/RUNBOOK.md` for the full list of inputs and failure handling.
