# Atya.Web.Middleware

*ASP.NET Core HTTP-edge adapters for Atya exceptions, Results, and RFC 9457 ProblemDetails.*

[![NuGet Version](https://img.shields.io/nuget/v/Atya.Web.Middleware?style=for-the-badge&logo=nuget&logoColor=white&label=NuGet&color=512BD4)](https://www.nuget.org/packages/Atya.Web.Middleware)
[![Downloads](https://img.shields.io/nuget/dt/Atya.Web.Middleware?style=for-the-badge&logo=nuget&logoColor=white&label=Downloads&color=512BD4)](https://www.nuget.org/packages/Atya.Web.Middleware)
![.NET 10.0](https://img.shields.io/badge/.NET%2010.0-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)
[![License: MIT](https://img.shields.io/badge/License-MIT-512BD4?style=for-the-badge)](https://github.com/AtyaLibraries/Atya/blob/main/packages/Web/Middleware/LICENSE)

## Overview

`Atya.Web.Middleware` is the ASP.NET Core adoption surface for Atya error handling. It wires the
`Atya.Errors.ProblemDetails` exception handler into the request pipeline and provides endpoint-boundary
helpers that convert `Result`, `Result<T>`, and `Error` values into ASP.NET Core `IResult` responses.

The package does not own RFC 9457 mapping rules. Exception taxonomy mapping and Result/Error mapping stay
inside `Atya.Errors.ProblemDetails`; this package calls those mappers exactly once at the HTTP edge.

## Features

- **Exception pipeline hook** - call `UseAtyaWebMiddleware()` to write mapped ProblemDetails responses for Atya exception taxonomy failures.
- **Result boundary helpers** - convert `Result`, `Result<T>`, or `Error` values to HTTP responses through `IResultToProblemDetailsMapper`.
- **Validation details passthrough** - validation targets and child details ride through `Error.Target` and `Error.Details`.
- **Small dependency surface** - built on ASP.NET Core abstractions plus Atya Guards, Exceptions, and ProblemDetails.

## Installation

**.NET CLI**
```bash
dotnet add package Atya.Web.Middleware
```

**Package Manager**
```powershell
Install-Package Atya.Web.Middleware
```

**PackageReference**
```xml
<PackageReference Include="Atya.Web.Middleware" Version="1.0.0" />
```

## Quick Start

```csharp
using Atya.Foundation.Results;
using Atya.Web.Middleware.Extensions;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddAtyaWebMiddleware();

var app = builder.Build();

app.UseAtyaWebMiddleware();

app.MapGet(
    "/customers/{id}",
    (string id, HttpContext httpContext) =>
    {
        Result<string> result = id == "42"
            ? Result.Success("Ada Lovelace")
            : Result.Failure<string>(
                "customers.not_found",
                "Customer was not found.",
                ErrorKind.NotFound);

        return result.ToHttpResult(httpContext);
    });

app.Run();
```

## Feature Tour

### Register the HTTP-edge services

```csharp
using Atya.Web.Middleware.Extensions;

builder.Services.AddAtyaWebMiddleware(
    configureMiddleware: options =>
    {
        options.CorrelationIdHeaderName = "X-Correlation-ID";
    },
    configureProblemDetails: options =>
{
    options.IncludeTraceId = true;
});
```

`AddAtyaWebMiddleware` registers the correlation middleware options and delegates RFC 9457 mapping to
`AddAtyaProblemDetails`, which registers the exception and Result mappers owned by
`Atya.Errors.ProblemDetails`.

### Add the exception middleware

```csharp
using Atya.Web.Middleware.Extensions;

app.UseAtyaWebMiddleware();
```

This accepts an incoming correlation id from the configured header, generates one when the request does not
provide it, echoes the value on the response, and composes the Atya ProblemDetails exception handler into
the ASP.NET Core pipeline. The same correlation id is exposed to `Atya.Errors.ProblemDetails`, so mapped
ProblemDetails responses include it in the configured correlation extension.

### Return Results from endpoints

```csharp
using Atya.Foundation.Results;
using Atya.Web.Middleware.Extensions;

static IResult GetCustomer(HttpContext httpContext)
{
    Result<string> result = Result.Failure<string>(
        "customers.not_found",
        "Customer was not found.",
        ErrorKind.NotFound);

    return result.ToHttpResult(httpContext);
}
```

Success is part of the public API contract: successful untyped `Result` values become `204 No Content`;
successful `Result<TValue>` values become `200 OK` with the JSON success value. Failures delegate to
`IResultToProblemDetailsMapper`. Overloads that accept an explicit mapper are available for advanced tests
and manually wired endpoints; the `HttpContext`-only overloads resolve the mapper from `RequestServices`.

### Return validation details through Error

```csharp
using Atya.Foundation.Results;

var error = new Error(
    "customers.invalid",
    "Customer is invalid.",
    target: null,
    details:
    [
        new Error("customers.email.required", "Email is required.", "email", kind: ErrorKind.Validation),
        new Error("customers.email.format", "Email is invalid.", "email", kind: ErrorKind.Validation)
    ],
    kind: ErrorKind.Validation);
```

No separate validation mapping dependency is required. `Atya.Errors.ProblemDetails` reads validation targets
and details from the Result/Error model.

## Error Codes

This package does not define error codes. It preserves the codes carried by `Atya.Foundation.Results.Error`
and the Atya exception taxonomy when those values are mapped by `Atya.Errors.ProblemDetails`.

## Why These Dependencies

- `Atya.Errors.ProblemDetails` owns RFC 9457 mapping and the ASP.NET Core exception handler.
- `Atya.Errors.Exceptions` supplies the exception taxonomy consumed by ProblemDetails.
- `Atya.Foundation.Guards` validates public entry points consistently across Atya packages.

## Compatibility

Targets `net10.0`.

## Links

- NuGet: https://www.nuget.org/packages/Atya.Web.Middleware
- Repository: https://github.com/AtyaLibraries/Atya/tree/main/packages/Web/Middleware
- Samples: https://github.com/AtyaLibraries/Atya/tree/main/packages/Web/Middleware/samples
- License: https://github.com/AtyaLibraries/Atya/blob/main/packages/Web/Middleware/LICENSE
- Atya Libraries: https://github.com/AtyaLibraries

## Migration from 1.x (2.0.0)

- **Correlation ids** follow the shared policy owned by `Atya.Diagnostics.Tracing`: at most 128 characters of
  letters, digits and `- _ . :`; several distinct header values are invalid; invalid or missing ids are replaced by a
  generated one. Set `AtyaWebMiddlewareOptions.AcceptInboundCorrelationId` to ignore inbound ids from untrusted callers
  and `CorrelationPolicy` to tune the limits. The accepted id reaches the response header (also on error responses),
  a logger scope (`CorrelationId`), `CorrelationContext.Current` and the `correlation.id` tag of `Activity.Current`
  when an Activity exists. It is not put in Activity baggage.
- **`ToHttpResult`** has three overloads with optional `mapper` and `success` parameters. Mapped problem details are written
  with their runtime type, so derived problem shapes keep their extra properties. Use `HttpSuccess.Created(...)`,
  `HttpSuccess.Accepted()`, `HttpSuccess.Created<T>(c => ...)` and `WithHeader(...)` for non-default success shapes.
  Passing `null` as the mapper now means "resolve the registered mapper".
- `UseAtyaWebMiddleware` and `AddAtyaWebMiddleware` are idempotent; the correlation wiring is a `PostConfigure`, so a
  consumer `CorrelationIdAccessor` becomes the fallback.
- The package no longer depends on `Atya.Errors.Exceptions` and now depends on `Atya.Diagnostics.Logging` and
  `Atya.Diagnostics.Tracing`. Requires `Atya.Errors.ProblemDetails` 2.0.0.
