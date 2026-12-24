# Atya.Http.Client

Typed HttpClient helpers that return Atya Result values, understand ProblemDetails failures, and propagate correlation identifiers.

[![NuGet Version](https://img.shields.io/nuget/v/Atya.Http.Client?style=for-the-badge&logo=nuget&logoColor=white&label=NuGet&color=512BD4)](https://www.nuget.org/packages/Atya.Http.Client)
[![Downloads](https://img.shields.io/nuget/dt/Atya.Http.Client?style=for-the-badge&logo=nuget&logoColor=white&label=Downloads&color=512BD4)](https://www.nuget.org/packages/Atya.Http.Client)
![.NET 10.0](https://img.shields.io/badge/.NET_10.0-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)
[![License: MIT](https://img.shields.io/badge/License-MIT-512BD4?style=for-the-badge)](https://github.com/AtyaLibraries/Atya/blob/main/packages/Http/Client/LICENSE)

## Overview

`Atya.Http.Client` wraps `HttpClient` calls in `Result` and `Result<T>` so callers handle expected upstream failures without exception control flow. It reads RFC ProblemDetails responses, aligns status-to-error-kind behavior with `Atya.Errors.ProblemDetails`, and forwards correlation identifiers on outbound requests.

## Installation

```bash
dotnet add package Atya.Http.Client
```

## Quick Start

<!-- compile -->
```csharp
using Atya.Http.Client;
using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();
services.AddAtyaHttpClient(options =>
{
    options.CorrelationIdAccessor = () => "current-correlation-id";
});

using var provider = services.BuildServiceProvider();
var client = provider.GetRequiredService<AtyaHttpClient>();

using var request = new HttpRequestMessage(HttpMethod.Get, "https://api.example.test/customers/42");
var result = await client.SendJsonAsync<CustomerDto>(request);

if (result.IsSuccess)
{
    Console.WriteLine(result.Value.Name);
}
else
{
    Console.WriteLine(result.Error.Code);
}

public sealed record CustomerDto(string Name);
```

## Feature Tour

### Command-style calls

Use `SendAsync` when the response body is not part of the success contract:

```csharp
using var request = new HttpRequestMessage(HttpMethod.Delete, "https://api.example.test/customers/42");
var result = await client.SendAsync(request);
```

### JSON calls

Use `SendJsonAsync<TValue>` when a successful response contains JSON:

```csharp
using var request = new HttpRequestMessage(HttpMethod.Get, "https://api.example.test/customers/42");
var result = await client.SendJsonAsync<CustomerDto>(request);
```

### Verb conveniences

`GetJsonAsync<T>`, `PostAsync` / `PostJsonAsync<TRequest, TResponse>`, `PutAsync` / `PutJsonAsync`, `PatchAsync` / `PatchJsonAsync` and `DeleteAsync` build one request, send it through the same pipeline and return a `Result`, so the common calls need no `HttpRequestMessage`:

```csharp
Result<Order> order = await client.GetJsonAsync<Order>("orders/42", ct);
Result<Order> created = await client.PostJsonAsync<NewOrder, Order>("orders", new NewOrder("Ada", "SKU-1"), ct);
Result updated = await client.PutAsync("orders/42", new NewOrder("Ada", "SKU-2"), ct);
Result removed = await client.DeleteAsync("orders/42", ct);
```

A relative URI resolves against the `HttpClient` base address, bodies are serialized with `AtyaHttpClientOptions.JsonSerializerOptions` as `application/json`, and transport failures, timeouts and non-success statuses are failure results as for the raw path. A null argument is a programmer error and throws. The conveniences do not cover per-request headers, content negotiation or non-JSON bodies: for full control keep using `SendAsync` and `SendJsonAsync` with your own `HttpRequestMessage`, which stay the supported raw path.

### Correlation

`AtyaHttpClientOptions.CorrelationIdAccessor` provides the current correlation id. The client forwards it through `X-Correlation-ID` unless the request already has that header.

## Error Codes

| Code | Meaning |
|---|---|
| `atya.http.client.http_failure` | The upstream response was not successful and did not provide a specific Atya error code in ProblemDetails. |
| `atya.http.client.empty_json_response` | The upstream response succeeded but the JSON body deserialized to `null`. |
| `atya.http.client.transport_failure` | The request failed in transport (`HttpRequestException`) or the body could not be read; kind `Unavailable`. |
| `atya.http.client.timeout` | The request timed out; kind `Timeout`. Cancellation by the caller's own token still throws `OperationCanceledException`. |
| `atya.http.client.body_too_large` | The response body exceeded `MaxResponseBodyBytes` (or `MaxProblemBodyBytes` for an error body). |
| `atya.http.client.malformed_payload` | The JSON was truncated, invalid or deeper than `MaxJsonDepth`. |
| `atya.http.client.unexpected_content_type` | A success response did not carry JSON. |

When an upstream ProblemDetails payload contains the `errorCode` extension from `Atya.Errors.ProblemDetails`, that code is returned instead of `atya.http.client.http_failure`.

## Why These Dependencies

- `Atya.Foundation.Results` provides the `Result` and `Error` model every call returns.
- `Atya.Diagnostics.Tracing` provides `CorrelationContext`, which the correlation handler reads to forward `X-Correlation-ID`.
- `Atya.Foundation.Guards` validates public entry points and options.
- `Microsoft.Extensions.Http` provides the typed-client registration surface (`AddAtyaHttpClient`); `Microsoft.Extensions.DependencyInjection.Abstractions` the DI contracts.

There is deliberately no ASP.NET Core and no `Atya.Errors.ProblemDetails` dependency: the client parses RFC 9457 bodies with its own internal type, so workers, MAUI and Blazor WebAssembly can use it. A ProblemDetails `errorCode` extension from an upstream built with `Atya.Errors.ProblemDetails` is read from the JSON, not from that package.

## Links

- Repository: https://github.com/AtyaLibraries/Atya/tree/main/packages/Http/Client
- NuGet: https://www.nuget.org/packages/Atya.Http.Client
- License: https://github.com/AtyaLibraries/Atya/blob/main/packages/Http/Client/LICENSE

## Migration from 1.x (2.0.0)

- **No ASP.NET Core and no ProblemDetails package.** The client parses RFC 9457 bodies with its own internal type, so workers,
  MAUI and Blazor WebAssembly no longer inherit `Microsoft.AspNetCore.App`. `AtyaHttpClientOptions.ProblemDetailsOptions`
  is removed; use `StatusKindOverrides` (HTTP status to `ErrorKind`) instead.
- **Operational failures are results, not exceptions.** `HttpRequestException` becomes `transport_failure` (`Unavailable`),
  a timeout becomes `timeout` (`Timeout`), body read errors become `transport_failure`. Cancellation by the caller's token still
  throws `OperationCanceledException`; any other exception propagates. You can remove `try/catch` around client calls.
- **Transport status wins.** The error kind comes from the HTTP status (400 Validation, 401, 403, 404, 408/504 Timeout, 409,
  429 TooManyRequests, 503 Unavailable, other 5xx Unexpected, other 4xx Failure). A body `status` that disagrees is ignored and logged.
- **Bounded reads.** `MaxResponseBodyBytes` (1 MiB), `MaxProblemBodyBytes` (64 KiB) and `MaxJsonDepth` (32) are configurable;
  oversize bodies fail with `body_too_large`, truncated or too-deep JSON with `malformed_payload`, non-JSON success bodies with
  `unexpected_content_type`. Error responses with non-JSON, oversized or malformed bodies fall back to `http_failure`.
- **Targets** (`Error.Target`) contain scheme, host, port and path only; never query string, user info or fragment (`ErrorTarget`).
- **Correlation** is added by `CorrelationPropagationHandler`, registered by `AddAtyaHttpClient`. It reads
  `CorrelationContext.Current` (fallback `CorrelationIdAccessor`), validates the id and never overwrites an existing header or uses
  Activity baggage. If you construct `AtyaHttpClient` yourself, compose the handler explicitly.
- `AtyaHttpClient` takes an `ILogger<AtyaHttpClient>`. `AddAtyaHttpClient` is idempotent.
- Requires `Atya.Foundation.Results` 1.2.0 (new `ErrorKind` values).
