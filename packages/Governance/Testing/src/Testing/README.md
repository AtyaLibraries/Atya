# Testing

Small test-only helpers for Atya packages and applications.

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

