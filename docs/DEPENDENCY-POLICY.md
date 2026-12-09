# Dependency policy

How the packages in this repository are allowed to depend on each other, and how CI enforces it.

## The dependency matrix

The Constitution (`AtyaLibraries/platform`, `ecosystem/ecosystem.json`, `allowedDependencies` per package) lists which `Atya.*` packages each package may depend on. A reference outside that list is a build-review failure, and the Constitution calls a matrix mismatch a release blocker.

`platform` is private, so CI here cannot read it. `eng/dependency-matrix.json` is a checked-in mirror of this repository's rows:

| File | Role |
|---|---|
| `eng/dependency-matrix.json` | the mirror, with the platform commit and policy version it was generated from |
| `eng/Update-DependencyMatrix.ps1` | regenerates the mirror from platform (`gh api`, or `-ManifestPath` for a local checkout) |
| `eng/Test-DependencyMatrix.ps1` | the check: compares every project's `Atya.*` references with the mirror |
| `eng/Test-DependencyMatrix.SelfTest.ps1` | seeds one defect at a time in a throw-away tree and asserts that the check fails |

CI runs the self-test and then the check on every pull request (`dependency matrix` job).

### What the check enforces

For every packable project under `packages/<Family>/<Name>/src`:

- every `PackageReference` to an `Atya.*` package, and every `ProjectReference` to a project that has a `PackageId`, must be an allowed edge;
- every allowed edge must be used. An edge the matrix allows but the project does not reference is drift, and fails: the matrix row is stale;
- a package without a row, a row without a project, and a `ProjectReference` that does not exist all fail;
- `Atya.Foundation.Guards`, `Atya.Foundation.Abstractions` and `Atya.Foundation.Results` may be referenced by any package without a row entry (Constitution `dependencyRules`), and are never reported as missing;
- a `ProjectReference` to a project with no `PackageId` (a source generator or analyzer) is not a package edge and is ignored.

### Changing an edge

1. Amend the row in `platform` (`ecosystem.json`, with a Constitution version bump) and merge it.
2. Run `./eng/Update-DependencyMatrix.ps1` and commit the regenerated mirror in the same pull request as the `.csproj` change.

A pull request that changes a reference without the matrix, or the mirror without the reference, fails CI. Do not edit the mirror by hand.

## Packed dependency graph

The matrix check reads project files. What consumers actually receive is the packed `.nupkg` and the restore graph behind it, so a second check inspects those after `dotnet pack` (`pack and validate all packages` job):

| File | Role |
|---|---|
| `eng/package-archetypes.json` | the archetype of every package, and the FrameworkReferences each archetype may carry |
| `eng/Test-PackedGraph.ps1` | the check: each `.nupkg` nuspec against the policy below and against the project's `obj/project.assets.json` |
| `eng/Test-PackedGraph.SelfTest.ps1` | seeds one violation at a time in a throw-away tree and asserts that the check fails |

### Range policy

- **Every dependency is a floor-only minimum.** `1.2.3` in a nuspec means `[1.2.3, )`. Upper bounds, exact pins and wildcards are rejected. The tradeoff is deliberate: a cap such as `[1.2.3, 2.0.0)` protects against a future breaking release but blocks consumers from taking a compatible or newer version of a shared package, and it breaks the diamond when two Atya packages disagree. A real incompatibility is handled by releasing a fixed version, not by capping mechanically.
- **The floor is the version the package was built and tested against.** If `Directory.Packages.props` pins a package, the nuspec floor is exactly that pin (central package management writes it, and the check fails if it ever differs).
- Prerelease floors on stable packages are already rejected by package validation (NU5104); this check does not repeat that.

### Intended dependency set

For each package, with the project that builds it:

1. every direct runtime reference (a `PackageReference` without `PrivateAssets="all"`, and a `ProjectReference` to a packable project) must appear in the nuspec;
2. every nuspec dependency must be either direct or part of the project's restore closure.

Central transitive pinning (`CentralPackageTransitivePinningEnabled`) also writes some transitive packages into the nuspec; today those are real members of the closure (for example `Atya.Foundation.Abstractions` under `Atya.Messaging.Outbox`) and are allowed, with their pinned floor. A nuspec dependency that is neither direct nor in the closure, for example a sample or benchmark package promoted into a published nuspec, is a leak and fails.

### Archetypes

| Archetype | May reference | Packages |
|---|---|---|
| `framework-neutral` | no `FrameworkReference` at all, in the nuspec or anywhere in the restore closure; no `Microsoft.AspNetCore.*` package | most packages, including `Atya.Messaging.Outbox.PostgreSql` and `Atya.Application.Idempotency.PostgreSql` |
| `hosting` | as framework-neutral; `Microsoft.Extensions.Hosting.*` packages are fine | `Atya.Hosting.BackgroundServices` |
| `aspnetcore-server` | `Microsoft.AspNetCore.App` | `Atya.Web.Middleware`, `Atya.Web.HealthChecks`, `Atya.Errors.ProblemDetails`, `Atya.Diagnostics.OpenTelemetry` |
| `tooling` | none (a .NET tool or an analyzer) | `Atya.Tooling.Cli`, `Atya.Governance.CodeQuality` |
| `content` | none (an MSBuild SDK) | `Atya.Build.Sdk` |

The closure matters. `Atya.Diagnostics.OpenTelemetry` depends directly on `OpenTelemetry.Instrumentation.AspNetCore`, and that package carries a `FrameworkReference` to `Microsoft.AspNetCore.App`. The Atya nuspec itself lists no framework reference, but every consumer of the package, a worker included, ends up referencing the ASP.NET Core shared framework. The package is therefore declared `aspnetcore-server`, which records the fact. Whether OpenTelemetry should be split so that a non-web host can consume it without ASP.NET Core was rejected for now (ATYA-012, no adopter evidence) and enters through the new-package admission form if someone needs it.

The Constitution ecosystem manifest has no archetype axis yet; `eng/package-archetypes.json` is the source of truth until it does.

### Adding or changing a package

A new package needs a row in the Constitution catalog (platform), a refreshed `eng/dependency-matrix.json`, and an archetype in `eng/package-archetypes.json`. CI fails if a packed package has no archetype, and `-RequireAll` fails if a declared package was not packed.
