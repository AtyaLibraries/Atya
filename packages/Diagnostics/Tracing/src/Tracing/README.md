# Atya.Diagnostics.Tracing

Provider-agnostic tracing helpers for .NET applications built on `System.Diagnostics.Activity`.

## Installation

```bash
dotnet add package Atya.Diagnostics.Tracing
```

## What This Package Provides

- DI registration for a package-owned `ActivitySource`.
- Convenience methods for internal, client, server, producer, and consumer activities.
- Correlation id ownership for all Atya packages: the default header name (`CorrelationHeader`), the id policy (`CorrelationIdPolicy`: 128 characters, alphanumeric plus `- _ . :`) and the ambient `CorrelationContext` carrier. It uses an `AsyncLocal`, tags `Activity.Current` with `correlation.id` when an Activity exists, and never uses Activity baggage or creates an Activity.
- Common tag helpers for correlation, tenant, user, entity, dependency, messaging, outcomes, and errors.
- Optional service/default tags applied to package-created activities.
- Lightweight trace-context snapshots and W3C propagation header helpers.

This package intentionally does not configure OpenTelemetry SDK exporters, logging providers, ASP.NET Core middleware, or vendor-specific integrations.

## Quick Start

```csharp
using Atya.Diagnostics.Tracing.Abstractions;
using Atya.Diagnostics.Tracing.Extensions;

services.AddAtyaTracing(options =>
{
    options.ActivitySourceName = "Orders.Service";
    options.ActivitySourceVersion = "1.0.0";
    options.ServiceName = "Orders.Service";
    options.ServiceVersion = "1.0.0";
    _ = options.AddDefaultTag("deployment.environment", "production");
});

public sealed class OrderProcessor(IActivitySourceAccessor activitySource)
{
    public void Process(int orderId)
    {
        using var activity = activitySource.StartInternalActivity("orders.process");

        _ = activity?
            .SetOperationName("ProcessOrder")
            .SetEntity("Order", orderId)
            .MarkSuccess();
    }
}
```

## Propagation

```csharp
var snapshot = TraceContextSnapshot.CaptureCurrent();

if (snapshot is not null)
{
    var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    snapshot.WriteTo(headers);
}
```

Use `snapshot.TryGetActivityContext(out var context)` to recreate an `ActivityContext` from a captured W3C `traceparent` value.

## Error Handling

`MarkError(Exception)` sets `ActivityStatusCode.Error`, `outcome=error` and `error.type`; the exception message is not recorded unless you call `MarkError(Exception, recordMessage: true)`. Trace context carried by `TraceContextSnapshot` is limited to a well-formed W3C `traceparent` and a `tracestate` of at most 512 characters; hierarchical activity ids are never propagated as `traceparent`. `ActivitySourceAccessor` returns `null` without building tags when no listener is attached. `MarkSuccess()` sets `ActivityStatusCode.Ok` and `outcome=success`.

## Compatibility

This package targets `net10.0`.

## Error Codes

This package does not define Result error codes. Invalid programmer input is rejected with standard .NET argument exceptions through `Atya.Foundation.Guards`.

## Why These Dependencies

- `Atya.Foundation.Guards` validates public entry points.
- `Microsoft.Extensions.Options` binds and validates `TracingOptions`.
- `Microsoft.Extensions.DependencyInjection.Abstractions` provides the registration surface without forcing a container.

Activities are `System.Diagnostics.Activity` from the base class library; no tracing SDK is referenced.

## Links

- NuGet: https://www.nuget.org/packages/Atya.Diagnostics.Tracing
- Repository: https://github.com/AtyaLibraries/Atya/tree/main/packages/Diagnostics/Tracing
- Samples: https://github.com/AtyaLibraries/Atya/tree/main/packages/Diagnostics/Tracing/samples
- License: https://github.com/AtyaLibraries/Atya/blob/main/packages/Diagnostics/Tracing/LICENSE
