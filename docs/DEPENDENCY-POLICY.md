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
