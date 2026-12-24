# Testing

Small test-only helpers for Atya packages and applications.
## Installation

Projects that use `Atya.Build.Sdk` and set `IsTestProject` receive this package automatically. Elsewhere, reference it from test projects only:

```bash
dotnet add package Atya.Governance.Testing
```

```xml
<PackageReference Include="Atya.Governance.Testing" Version="<latest-stable>" />
```

## Quick Start

<!-- compile -->
```csharp
using Atya.Governance.Testing.Contracts;
using Atya.Governance.Testing.Diagnostics;
using Atya.Governance.Testing.Json;

// Structural JSON comparison: formatting and property order do not matter.
JsonAssert.Equal("""{ "a": 1, "b": [1, 2] }""", """{"b":[1,2],"a":1}""");

// A mutable correlation id in the Func<string?> shape the Atya accessors take.
FakeCorrelationIdAccessor correlation = new("test-correlation-id");
Func<string?> accessor = correlation.AsAccessor();
correlation.Set("another-id");

// A problem-details body whose `errors` member must match the golden validation wire shape.
string problem = $$"""{ "status": 400, "errors": {{ValidationWireSchema.GoldenJson}} }""";
ValidationWireSchema.AssertConforms(problem);

Console.WriteLine(accessor());
```

A failed assertion throws `InvalidOperationException` describing the difference; invalid JSON arguments throw `ArgumentException`.


## Scope

This package should contain reusable testing helpers that are broadly useful across repositories:

- deterministic time helpers
- JSON test assertions
- fake diagnostics and security accessors
- framework-neutral result assertions
- small builders for common test data

## What does not belong

Keep this package intentionally boring. Do not add:

- helpers tied to one package's private internals
- production runtime dependencies
- large test frameworks or mocking frameworks
- random one-off helpers that do not repeat across packages
- web, host, or DI abstractions before a shared need is proven

Production projects must not reference this package. It is for test projects only.

## Helpers

- `FakeClock` (obsolete, removed in 2.0) exposes controllable `UtcNow`, `Now`, and `Today` values. It targets the retired `IClock`: use `Microsoft.Extensions.Time.Testing.FakeTimeProvider` (package `Microsoft.Extensions.TimeProvider.Testing`) for code that takes a `TimeProvider`.
- `JsonAssert` compares JSON structurally, ignoring formatting and property order.
- `FakeCorrelationIdAccessor` provides a mutable correlation id for diagnostics tests; `AsAccessor()` returns the `Func<string?>` shape that `AtyaHttpClientOptions.CorrelationIdAccessor` and the Web.Middleware accessor take.
- `FakeCurrentUser` (obsolete, removed in 2.0) provides a mutable authenticated or anonymous current user. No Atya package defines a current-user contract; create a `ClaimsPrincipal` directly.
- `ResultAssertions` checks common result-like shapes without referencing a specific result package.
- `ValidationFailureBuilder` creates framework-neutral validation failure data.
- `ValidationWireSchema` is the golden definition of the validation wire shape (the `errors` extension member: a JSON object keyed by target whose values are arrays of `{ propertyName, message, errorCode }`). `GoldenJson` exposes the fixture, shipped as an embedded resource; `AssertConforms(problemJson)` asserts a problem-details body conforms. See [Validation wire shape](#validation-wire-shape).

## Validation wire shape

`ValidationWireSchema.GoldenJson` is the agreed shape of the `errors` member of an Atya problem-details response, as produced by `Atya.Errors.ProblemDetails` for `Result` failures and consumed by `Atya.Http.Client`:

```json
{
  "email": [ { "propertyName": "email", "message": "Email is required.", "errorCode": "atya.contract.email_required" } ]
}
```

Adopters assert conformance of their own responses with `ValidationWireSchema.AssertConforms(responseBody)`. The values in the fixture are synthetic. The cross-package contract test (`Testing.UnitTests`, `ValidationWireContract*`) runs a real TestServer host against a real `AtyaHttpClient`.


## Error Codes

This package defines no error codes. It asserts on them: `ResultAssertions` and `ValidationWireSchema` check the codes your code produces, and the codes in the golden fixture are synthetic.

## Why These Dependencies

The package deliberately has no package dependencies, so adding it to a test project cannot change what the code under test resolves. Test frameworks, mocking and assertion libraries are supplied by the SDK-injected test setup, not by this package.

## Links

- [NuGet package](https://www.nuget.org/packages/Atya.Governance.Testing)
- [Source repository](https://github.com/AtyaLibraries/Atya/tree/main/packages/Governance/Testing)
- [Atya Libraries](https://github.com/AtyaLibraries)
