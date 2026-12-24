# Atya.Diagnostics.Metrics

Provider-agnostic metrics helpers for .NET applications built on `System.Diagnostics.Metrics`.

## What this package provides

- `IMeterAccessor` / `MeterAccessor` — managed `Meter` wrapper with DI support
- `MetricsOptions` — configuration model for service name, version, and `Meter` name
- `AddAtyaMetrics(...)` — one-call DI registration
- `CounterExtensions` / `HistogramExtensions` — convenience extensions for instrument creation
- `MetricTagNames` / `MetricTags` — well-known tag name constants and tag helpers

## What this package does not provide

This package intentionally does **not** configure:
- OpenTelemetry SDK or exporters
- Prometheus / OTLP / Graphite exporters
- Serilog or any logging provider
- ASP.NET Core middleware
- Vendor-specific integrations

## Installation

```bash
dotnet add package Atya.Diagnostics.Metrics
```

## Basic usage

```csharp
using System.Diagnostics.Metrics;
using Atya.Diagnostics.Metrics.Abstractions;
using Atya.Diagnostics.Metrics.Extensions;
using Atya.Diagnostics.Metrics.Tags;
using Microsoft.Extensions.DependencyInjection;

services.AddAtyaMetrics(options =>
{
    options.MeterName = "Orders.Service";
    options.MeterVersion = "1.0.0";
});
```

```csharp
public class OrderProcessor
{
    private readonly Counter<long> _ordersProcessed;

    public OrderProcessor(IMeterAccessor meterAccessor)
    {
        _ordersProcessed = meterAccessor.CreateCounter<long>("orders.processed");
    }

    public void Process(int orderId)
    {
        _ordersProcessed.IncrementSuccess(MetricTags.Operation("ProcessOrder"));
        // ...
    }
}
```

## Common tags

Use `MetricTags` and `MetricTagValues` to keep tag names and outcome values stable:

```csharp
counter.IncrementFailure(
    MetricTags.Operation("ProcessOrder"),
    MetricTags.ErrorType("timeout"));
```

## Dimensions must be bounded

A metric dimension multiplies the number of time series. Use only dimensions with a small, closed set of values (`operation`, `outcome`, `status`, `error.type`, `dependency.system`, `message.type`, `entity.type`). **Do not put `tenant.id`, `user.id` or `entity.id` on a metric**: they are unbounded, and they belong on spans and logs. `MetricTags.TenantId`, `UserId` and `EntityId` still exist for compatibility and are documented as unsafe for metrics; the full classification and the CI lint are in `docs/TELEMETRY-POLICY.md` in the repository. A later release will deprecate them.

## Allocation-free recording

The recording helpers (`Increment`, `IncrementBy`, `IncrementSuccess`, `IncrementFailure`, `RecordDuration`) bind to `params ReadOnlySpan` overloads when you list the tags at the call site, so the call allocates nothing, including the outcome tag of `IncrementSuccess` and `IncrementFailure`. When you already hold a `System.Diagnostics.TagList`, pass it with `in`; it is copied, never modified. The `params` array overloads remain for compatibility. Unit tests assert zero allocation per call, and the benchmark project measures it.

## Validation

`AddAtyaMetrics` validates that `MeterName` is not null or whitespace, and `MeterAccessor`
validates instrument names and observable callbacks before creating instruments.

## Error Codes

This package does not define Result error codes. Invalid programmer input is rejected with standard .NET argument exceptions through `Atya.Foundation.Guards`.

## Why These Dependencies

- `Atya.Foundation.Guards` validates public entry points.
- `Microsoft.Extensions.Options` binds and validates `MetricsOptions`.
- `Microsoft.Extensions.DependencyInjection.Abstractions` provides the registration surface without forcing a container.

The instruments themselves are `System.Diagnostics.Metrics` from the base class library; no exporter or SDK is referenced.

## Links

- NuGet: https://www.nuget.org/packages/Atya.Diagnostics.Metrics
- Repository: https://github.com/AtyaLibraries/Atya/tree/main/packages/Diagnostics/Metrics
- Samples: https://github.com/AtyaLibraries/Atya/tree/main/packages/Diagnostics/Metrics/samples
- License: https://github.com/AtyaLibraries/Atya/blob/main/packages/Diagnostics/Metrics/LICENSE
