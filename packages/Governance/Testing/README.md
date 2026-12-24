# Atya.Governance.Testing

Small test-only helpers for Atya packages and applications.

This package is intended for test projects only. Production projects should not reference it.

## Helpers

- `FakeClock` (obsolete, removed in 2.0) exposes controllable `UtcNow`, `Now`, and `Today` values. It targets the retired `IClock`: use `Microsoft.Extensions.Time.Testing.FakeTimeProvider` (package `Microsoft.Extensions.TimeProvider.Testing`) for code that takes a `TimeProvider`.
- `JsonAssert` compares JSON structurally, ignoring formatting and property order.
- `FakeCorrelationIdAccessor` provides a mutable correlation id for diagnostics tests; `AsAccessor()` returns the `Func<string?>` shape that `AtyaHttpClientOptions.CorrelationIdAccessor` and the Web.Middleware accessor take.
- `FakeCurrentUser` (obsolete, removed in 2.0) provides a mutable authenticated or anonymous current user. No Atya package defines a current-user contract; create a `ClaimsPrincipal` directly.
- `ResultAssertions` checks common result-like shapes without referencing a specific result package.
- `ValidationFailureBuilder` creates framework-neutral validation failure data.
- `ValidationWireSchema` is the golden definition of the validation wire shape (the `errors` extension member: a JSON object keyed by target whose values are arrays of `{ propertyName, message, errorCode }`). `GoldenJson` exposes the fixture, shipped as an embedded resource; `AssertConforms(problemJson)` asserts a problem-details body conforms. See [Validation wire shape](src/Testing/README.md#validation-wire-shape).

## Development

Restore, build, and test from the repository root:

```powershell
dotnet restore .\Testing.sln
dotnet build .\Testing.sln --configuration Release --no-restore -m:1
dotnet test .\Testing.sln --configuration Release --no-build -m:1
```

Pack the library:

```powershell
dotnet pack .\src\Testing\Testing.csproj --configuration Release --output .\artifacts\packages
```

## Publishing

Packages are published to nuget.org by pushing a release tag such as `v1.1.0`.

The tag workflow dispatches to the central `AtyaLibraries/publisher` repository, which publishes through the configured NuGet trusted-publishing policy. No per-repository NuGet API key is required.

NuGet package versions are immutable. Update the package `<Version>` in `src/Testing/Testing.csproj` before merging a release change, otherwise nuget.org will reject the already-published version.

For local package-feed publishing, see [LOCAL_NUGET.md](LOCAL_NUGET.md).
