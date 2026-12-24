# Atya.Errors.ProblemDetails

`Atya.Errors.ProblemDetails` adds RFC 9457-style ASP.NET Core problem details
responses for the exception types in `Atya.Errors.Exceptions` and failed
Result values from `Atya.Foundation.Results`.

It is intended for API boundaries where production services need consistent
HTTP status codes, stable problem type identifiers, trace/correlation metadata,
and safe handling of unexpected exceptions.

## Installation

```bash
dotnet add package Atya.Errors.ProblemDetails
```

## Compatibility

- Targets `net10.0`.
- Requires ASP.NET Core through the `Microsoft.AspNetCore.App` framework
  reference.
- Depends on `Atya.Errors.Exceptions`, `Atya.Foundation.Guards`, and
  `Atya.Foundation.Results`.

## Quick Start

Register the services and add the exception handler middleware early in the
pipeline.

<!-- compile -->
```csharp
using Atya.Errors.ProblemDetails.Extensions;
using Microsoft.AspNetCore.Builder;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddAtyaProblemDetails();

var app = builder.Build();

app.UseAtyaProblemDetails();

app.MapGet("/customers/{id}", (Guid id) =>
{
    throw new Atya.Errors.Exceptions.NotFoundException(
        $"Customer '{id}' was not found.",
        "customers.not_found");
});

app.Run();
```

The response is written as `application/problem+json` and includes the standard
problem details members plus Atya extension members when available.

```json
{
  "type": "urn:atya:problem-type:not-found",
  "title": "Not Found",
  "status": 404,
  "detail": "Customer '...' was not found.",
  "instance": "/customers/...",
  "traceId": "...",
  "errorCode": "customers.not_found"
}
```

## Default Mappings

| Exception | Status | Title | Type |
| --- | ---: | --- | --- |
| `ValidationException` | 400 | `Bad Request` | `urn:atya:problem-type:validation` |
| `BusinessRuleViolationException` | 422 | `Unprocessable Entity` | `urn:atya:problem-type:business-rule-violation` |
| `UnauthorizedException` | 401 | `Unauthorized` | `urn:atya:problem-type:unauthorized` |
| `ForbiddenException` | 403 | `Forbidden` | `urn:atya:problem-type:forbidden` |
| `NotFoundException` | 404 | `Not Found` | `urn:atya:problem-type:not-found` |
| `ConflictException` | 409 | `Conflict` | `urn:atya:problem-type:conflict` |
| `ConcurrencyException` | 409 | `Conflict` | `urn:atya:problem-type:concurrency-conflict` |
| `InfrastructureException` | 500 | `Internal Server Error` | `urn:atya:problem-type:infrastructure-failure` |
| unhandled exceptions | 500 | `Internal Server Error` | `urn:atya:problem-type:internal-server-error` |

Derived exception types use the first assignable mapping when an exact mapping
is not configured.

## Extension Members

| Extension | Included when |
| --- | --- |
| `traceId` | `IncludeTraceId` is `true`. The value is the 32-character W3C trace id of `Activity.Current` (no `00-` prefix, span id or flags); without a W3C activity it is `HttpContext.TraceIdentifier`. A hierarchical `Activity.Id` is never emitted. |
| `correlationId` | `CorrelationIdAccessor` returns a non-empty value. The default returns `null`: `Atya.Web.Middleware` wires the accessor to the validated correlation id; used alone, set it yourself. |
| `errorCode` | `IncludeErrorCode` is `true` and the exception has an Atya error code. |
| `metadata` | `IncludeExceptionMetadata` is `true` and the exception has metadata. |
| `errors` | The exception is an `Atya.Errors.Exceptions.ValidationException`, or a mapped Results error has `Kind` = `Validation` on itself or any child detail. |

Validation errors use this shape:

```json
{
  "propertyName": "Email",
  "message": "Email is required.",
  "errorCode": "validation.required"
}
```

Attempted values are omitted by default because they can contain sensitive user
input.

Failed Results validation errors use an object keyed by `Error.Target`. Multiple
errors for the same target are preserved in order. A targetless validation error
uses an empty-string key.

```json
{
  "Email": [
    {
      "propertyName": "Email",
      "message": "Email is required.",
      "errorCode": "validation.required"
    }
  ]
}
```

### Validation `errors` shape (opt-in unification)

The Result path writes `errors` as the golden validation wire shape: an object keyed by target whose values are arrays of `{ propertyName, message, errorCode }`. The exception path (`ValidationException`) writes a flat array by default, which is today's output and is unchanged. Set `ValidationErrorsShape` to make the exception path write the same map as the Result path:

```csharp
builder.Services.AddAtyaProblemDetails(options =>
{
    options.ValidationErrorsShape = ValidationErrorsShape.TargetMap; // default: Array
});
```

With `TargetMap`, entries of one property keep their order, a blank property name is keyed by the empty string, and the configured `ExtensionNames` are used for the entry members. `Atya.Http.Client` reads both shapes and rebuilds the same details. **The default flips to `TargetMap` in the next major version**; set it now to move early.

Attempted values are sensitive input: they are never written unless `IncludeValidationAttemptedValues` is set, in either shape (the Result path never has them).

## Results Mapping

`IResultToProblemDetailsMapper` maps failed `Result`, failed `Result<TValue>`,
or an `Error` directly to `Microsoft.AspNetCore.Mvc.ProblemDetails`. Successful
results are not errors and throw `InvalidOperationException` when passed to the
mapper.

```csharp
using Atya.Errors.ProblemDetails.Abstractions;
using Atya.Foundation.Results;

app.MapGet("/customers/{id}", (
    Guid id,
    HttpContext httpContext,
    IResultToProblemDetailsMapper mapper) =>
{
    Result result = Result.Failure(new Error(
        "customers.not_found",
        $"Customer '{id}' was not found.",
        ErrorKind.NotFound));

    return result.IsSuccess
        ? Results.NoContent()
        : Results.Problem(mapper.Map(result, httpContext));
});
```

Default Results error-kind mappings are:

| ErrorKind | Status | Title | Type |
| --- | ---: | --- | --- |
| `Validation` | 400 | `Bad Request` | `urn:atya:problem-type:validation` |
| `Failure` | 422 | `Unprocessable Entity` | `urn:atya:problem-type:failure` |
| `NotFound` | 404 | `Not Found` | `urn:atya:problem-type:not-found` |
| `Conflict` | 409 | `Conflict` | `urn:atya:problem-type:conflict` |
| `Unauthorized` | 401 | `Unauthorized` | `urn:atya:problem-type:unauthorized` |
| `Forbidden` | 403 | `Forbidden` | `urn:atya:problem-type:forbidden` |
| `Unexpected` | 500 | `Internal Server Error` | `urn:atya:problem-type:internal-server-error` |

`ErrorKind.Failure` maps to 422 by default because it represents an expected
operation failure for a syntactically valid request that the service understood
but could not process as requested. Use `MapError` when a service needs a
different public contract for its own failure category.

### Result details and 5xx security

Result errors mapped to statuses from 500 through 599 use the same secure-detail
policy as exception errors. By default, `detail` is `An unexpected error
occurred.` and error-derived extensions such as the error code and nested
validation errors are omitted. Trace and correlation identifiers remain
available because they are generated by the request pipeline rather than copied
from the error.

Non-5xx mappings retain their existing behavior: the error message is used as
`detail`, and configured error-code and validation extensions are emitted.

An application may intentionally disclose one reviewed Result detail by using a
`MapError` detail factory. The factory controls only `detail`; error-derived
extensions remain redacted for 5xx responses.

```csharp
builder.Services.AddAtyaProblemDetails(options =>
{
    options.MapError(
        ErrorKind.Unexpected,
        StatusCodes.Status500InternalServerError,
        "Internal Server Error",
        "urn:example:problem-type:internal-server-error",
        static (error, _) => error.Message); // Review before enabling.
});
```

This is a behavioral compatibility change from version 1.1.0 and earlier,
which could copy Result error content into a 5xx response. Migration normally
requires no code change. If a client has an approved dependency on a public 5xx
detail, configure a narrow `MapError` factory that returns only that documented
content. To roll back before publication, revert the isolated policy change. To
restore a reviewed legacy detail after publication, use the explicit mapping
above while preparing a forward package update; published packages and tags
must not be rewritten.

## Configuration

```csharp
builder.Services.AddAtyaProblemDetails(options =>
{
    options.IncludeExceptionMetadata = true;
    options.IncludeTraceId = true;
    options.IncludeValidationAttemptedValues = false;

    options.CorrelationIdAccessor = httpContext =>
        httpContext.Request.Headers.TryGetValue("X-Request-ID", out var values)
            ? values.ToString()
            : null;

    options.Map<TimeoutException>(
        StatusCodes.Status504GatewayTimeout,
        "Gateway Timeout",
        "urn:atya:problem-type:gateway-timeout",
        static (_, _) => "The upstream service did not respond in time.");

    // Remap the default ErrorKind.Failure contract for this service.
    options.MapError(
        ErrorKind.Failure,
        StatusCodes.Status400BadRequest,
        "Bad Request",
        "urn:example:problem-type:invalid-command");

    options.ExtensionNames.Errors = "validationErrors";
    options.ExtensionNames.Metadata = null;

    // Runs for exceptions and for failed Results, after the Atya extensions are added.
    // context.Exception is set on the exception path, context.Error on the result path.
    options.Customize = context =>
    {
        context.ProblemDetails.Extensions["service"] = "orders-api";
    };
});
```

`Map<TException>` replaces an existing mapping for the same exception type,
trims the title and type values, and rejects HTTP status codes outside the
standard `100` through `599` range. At host start every mapped status must be
`400` through `599` unless `AllowNonErrorStatusCodes` is set, and extension
names must be distinct and must not be RFC 9457 members (`type`, `title`,
`status`, `detail`, `instance`); a `null` extension name disables that extension.
Mappers snapshot the options when they are constructed, so later changes to the
options object do not affect them. When several exception mappings apply, the most
specific (deepest) type wins, independent of registration order. `RemoveMapping<TException>()` removes one
mapping, and `ClearMappings()` lets a service fully own its public error
contract.

## Exception Details

Unhandled exceptions and mapped 500-level exceptions are deliberately sanitized
by default:

```json
{
  "status": 500,
  "title": "Internal Server Error",
  "detail": "An unexpected error occurred."
}
```

Only enable raw exception details for trusted environments.

```csharp
builder.Services.AddAtyaProblemDetails(options =>
{
    options.IncludeExceptionDetailsPredicate = (httpContext, exception) =>
        builder.Environment.IsDevelopment();
});
```

Known Atya exceptions below status 500 use their exception message as `detail`.
For mapped 500-level exceptions, use a safe `Map<TException>` detail factory
when a public detail is useful.

## Versioning

Stable packages use SemVer and are produced from `vMAJOR.MINOR.PATCH` tags.
Problem type URIs, extension names, public types, and serialized JSON member
names are treated as compatibility contracts.

## Support

Report issues in the [Atya repository](https://github.com/AtyaLibraries/Atya/issues). Include the package version,
target framework, ASP.NET Core version, and a minimal reproduction whenever
possible.

## Migration from 1.x

- `DefaultExceptionToProblemDetailsMapper` and `DefaultResultToProblemDetailsMapper` have one public
  constructor (`IOptions<AtyaProblemDetailsOptions>`). Use `Create(AtyaProblemDetailsOptions)` for tests
  and manual composition. Registering both the concrete options type and `IOptions<>` no longer breaks DI.
- `traceId` is now the 32-hex W3C trace id instead of the full `traceparent` value (wire-visible).
- The default `CorrelationIdAccessor` no longer reads `X-Correlation-ID`; use `Atya.Web.Middleware` or set the accessor.
- `Customize` (new) runs on both paths; `CustomizeProblemDetails` is obsolete and runs on the exception path only.
- New default rows: `ErrorKind.TooManyRequests` 429, `ErrorKind.Unavailable` 503 and `ErrorKind.Timeout` 504
  (503/504 detail and error code are masked like other 5xx). No `Retry-After` is emitted.
- Requires `Atya.Foundation.Results` 1.2.0. Because `ErrorKind` gained values, exhaustive `switch` expressions over it in
  consumer code need new arms.
- Mapped status codes outside 400-599 fail startup unless `AllowNonErrorStatusCodes` is set; mapping outcomes can change
  for apps that depended on registration order.

## Error Codes

The `errorCode` member of a response is not defined by this package. It is copied from the thrown `AtyaException.ErrorCode` (the defaults live in `Atya.Errors.Exceptions`, for example `resource.not_found`) or from the `Code` of a failed `Result`'s error, and only when `IncludeErrorCode` is `true`. Codes you define yourself should follow `atya.{area}.{name}.{error}`. For responses with a status from 500 through 599 the code is omitted by default (see "Result details and 5xx security"), so a client must not depend on an error code being present on a 5xx.

## Why These Dependencies

- `Microsoft.AspNetCore.App` (framework reference) provides `ProblemDetails`, the exception handler middleware and the endpoint types the package plugs into.
- `Atya.Errors.Exceptions` is the exception taxonomy whose types the default mappings translate into statuses.
- `Atya.Foundation.Results` supplies the `Result` and `Error` values mapped by `IResultToProblemDetailsMapper`.
- `Atya.Foundation.Guards` validates public entry points and configuration.

## Links

- [NuGet package](https://www.nuget.org/packages/Atya.Errors.ProblemDetails)
- [Source repository](https://github.com/AtyaLibraries/Atya/tree/main/packages/Errors/ProblemDetails)
- [Atya Libraries](https://github.com/AtyaLibraries)
