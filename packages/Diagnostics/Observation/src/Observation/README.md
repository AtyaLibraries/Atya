# Atya.Diagnostics.Observation

Atya.Diagnostics.Observation is a thin composition package for the diagnostics building blocks.

It gives you one clean registration point for:
- logging
- tracing
- metrics

This package does not replace the lower-level packages.
It sits above them and helps you apply shared service identity and consistent naming.

## What this package provides

- `AddAtyaObservation(...)`
- shared `ObservationOptions`
- shared service identity mapping
- consistent defaults for tracing and metrics names
- optional enable/disable flags for logging, tracing, and metrics

## What this package does not provide

This package intentionally does **not** configure:
- OpenTelemetry SDK
- OTLP / Jaeger / Zipkin / Prometheus exporters
- Serilog
- ASP.NET Core middleware
- dashboards
- sinks
- vendor-specific integrations

## Installation

```bash
dotnet add package Atya.Diagnostics.Observation
```

## Basic usage

<!-- compile -->
```csharp
using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();

services.AddAtyaObservation(options =>
{
    options.ServiceName = "Samples.OrderProcessor";
    options.ServiceVersion = "1.0.0";
});
```

For the common case, pass the service identity directly:

```csharp
services.AddAtyaObservation("Samples.OrderProcessor", serviceVersion: "1.0.0");
```

## Shared naming behavior

```csharp
services.AddAtyaObservation(options =>
{
    options.ServiceName = "Orders.Service";
});
```

Defaults:
- `ActivitySourceName = ServiceName`
- `MeterName = ServiceName`

Override when needed:

```csharp
services.AddAtyaObservation(options =>
{
    options.ServiceName = "Orders.Service";
    options.ActivitySourceName = "Orders.Tracing";
    options.MeterName = "Orders.Metrics";
});
```

## Selective registration

```csharp
services.AddAtyaObservation(options =>
{
    options.ServiceName = "Orders.Service";
    options.ConfigureLogging = true;
    options.ConfigureTracing = true;
    options.ConfigureMetrics = false;
});
```

## Example with lower-level packages

```csharp
public sealed class OrderProcessor
{
    private readonly ILogger<OrderProcessor> _logger;
    private readonly IActivitySourceAccessor _activitySourceAccessor;
    private readonly IMeterAccessor _meterAccessor;
    private readonly Counter<long> _requests;
    private readonly Histogram<double> _duration;

    public OrderProcessor(
        ILogger<OrderProcessor> logger,
        IActivitySourceAccessor activitySourceAccessor,
        IMeterAccessor meterAccessor)
    {
        _logger = logger;
        _activitySourceAccessor = activitySourceAccessor;
        _meterAccessor = meterAccessor;

        _requests = _meterAccessor.CreateCounter<long>("orders.processed");
        _duration = _meterAccessor.CreateHistogram<double>("orders.duration", unit: "ms");
    }

    public async Task ProcessAsync(Guid orderId, CancellationToken cancellationToken = default)
    {
        using var scope = _logger.BeginScope(new Dictionary<string, object?>
        {
            ["OperationName"] = "ProcessOrder",
            ["OrderId"] = orderId
        });

        using var activity = _activitySourceAccessor.StartInternalActivity("ProcessOrder");
        var startedAt = Stopwatch.GetTimestamp();

        _requests.Add(1);

        try
        {
            await Task.Delay(50, cancellationToken);
            _duration.Record(Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds);
        }
        catch
        {
            _duration.Record(Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds);
            throw;
        }
    }
}
```

## When to use this package

Use this package when you want:
- one diagnostics registration entry point
- shared service identity across diagnostics packages
- a simpler onboarding experience for new services
- consistent diagnostics naming across your applications

Use the lower-level packages directly when you need more control over one specific area.

## Validation

`ServiceName` is required and cannot be null, empty, or whitespace.
Names and versions are trimmed before they are mapped to tracing and metrics options.

A missing `ServiceName` is reported by options validation (at host start with `ValidateOnStart`, or on the first access to the options or the identity). It is never reported by a half-finished registration: `AddAtyaObservation` always registers the same services, so a service name that is supplied later (for example by `services.Configure<ObservationOptions>(...)` from host configuration) still reaches the identity and every child.

## One identity, one callback invocation

- The `configure` callback runs exactly once per `AddAtyaObservation` call. Its result is one snapshot that is copied into `ObservationOptions` and decides the `ConfigureLogging`, `ConfigureTracing` and `ConfigureMetrics` registrations. A callback that is not pure (a counter, a generated id) therefore cannot make the options, the identity and the children disagree.
- `ObservationIdentity` is a singleton resolved once from the final `ObservationOptions` (callback plus any later `Configure`). Tracing (`ActivitySourceName`, `ActivitySourceVersion`) and metrics (`MeterName`, `MeterVersion`) options are configured from that same instance, and `Atya.Diagnostics.OpenTelemetry` projects it into the OpenTelemetry resource. Diagnostics.Observation is the only place that normalizes and validates the service name and version.
- The three toggles are decided when `AddAtyaObservation` runs. Changing them with a later `Configure<ObservationOptions>` does not add or remove registrations.

Behavior note (release note for 1.0.3): earlier versions ran the callback twice and returned before registering the tracing and metrics services when the callback left `ServiceName` empty.

## Error Codes

This package does not define Result error codes. Invalid programmer input is rejected with standard .NET argument exceptions through `Atya.Foundation.Guards`.

## Why These Dependencies

- `Atya.Diagnostics.Logging`, `Atya.Diagnostics.Metrics` and `Atya.Diagnostics.Tracing` are the three layers this package composes behind one identity.
- `Atya.Foundation.Guards` validates public entry points.
- `Microsoft.Extensions.Options` binds and validates `ObservationOptions`.
- `Microsoft.Extensions.DependencyInjection.Abstractions` provides the registration surface without forcing a container.

## Links

- NuGet: https://www.nuget.org/packages/Atya.Diagnostics.Observation
- Repository: https://github.com/AtyaLibraries/Atya/tree/main/packages/Diagnostics/Observation
- Samples: https://github.com/AtyaLibraries/Atya/tree/main/packages/Diagnostics/Observation/samples
- License: https://github.com/AtyaLibraries/Atya/blob/main/packages/Diagnostics/Observation/LICENSE
