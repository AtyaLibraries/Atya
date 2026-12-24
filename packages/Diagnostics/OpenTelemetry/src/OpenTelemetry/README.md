# Atya.Diagnostics.OpenTelemetry

`Atya.Diagnostics.OpenTelemetry` is the host-facing OpenTelemetry integration package for Atya diagnostics libraries. It wires OpenTelemetry logging, tracing, and metrics, Atya service identity, resource metadata, optional instrumentations, and OTLP export through one dependency-injection entry point.

## Supported Framework

This package intentionally targets `net10.0` only. Consumers must run on .NET 10 or a compatible later runtime selected by the .NET host.

## Installation

```shell
dotnet add package Atya.Diagnostics.OpenTelemetry
```

## Quick Start

```csharp
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Exporter;

services.AddAtyaOpenTelemetry(options =>
{
    options.Observation.ServiceName = "Orders.Service";
    options.Observation.ServiceVersion = "1.0.0";
    options.EnableLogging = true;
    options.ActivitySources.Add("Orders.Workflows");
    options.Meters.Add("Orders.Business");

    options.Resource.ServiceNamespace = "orders";
    options.Resource.DeploymentEnvironment = "production";

    options.Instrumentations.AspNetCore.Enabled = true;
    options.Instrumentations.HttpClient.Enabled = true;
    options.Instrumentations.SqlClient.Enabled = true;
    options.Instrumentations.SqlClient.CaptureSqlText = false;
    options.Instrumentations.Runtime.Enabled = true;

    options.Exporters.Console.Enabled = true;
    options.Exporters.Otlp.Enabled = true;
    options.Exporters.Otlp.Endpoint = "http://otel-collector:4317";
    options.Exporters.Otlp.Protocol = OtlpExportProtocol.Grpc;
});
```

## Configuration Binding

Bind from the default `OpenTelemetry` configuration section:

```json
{
  "OpenTelemetry": {
    "Observation": {
      "ServiceName": "Orders.Service",
      "ServiceVersion": "1.0.0"
    },
    "EnableLogging": true,
    "EnableTracing": true,
    "EnableMetrics": true,
    "EnableObservationLogging": false,
    "ActivitySources": [ "Orders.Workflows" ],
    "Meters": [ "Orders.Business" ],
    "Resource": {
      "ServiceNamespace": "orders",
      "DeploymentEnvironment": "production",
      "Attributes": {
        "team": "platform"
      }
    },
    "Logging": {
      "IncludeFormattedMessage": true,
      "IncludeScopes": true,
      "ParseStateValues": true
    },
    "Instrumentations": {
      "AspNetCore": { "Enabled": true },
      "HttpClient": { "Enabled": true },
      "SqlClient": {
        "Enabled": true,
        "CaptureSqlText": false
      },
      "Runtime": { "Enabled": true }
    },
    "Exporters": {
      "Console": {
        "Enabled": true
      },
      "Otlp": {
        "Enabled": true,
        "Endpoint": "http://otel-collector:4317",
        "Protocol": "Grpc",
        "Headers": {
          "x-service": "orders"
        }
      }
    }
  }
}
```

```csharp
services.AddAtyaOpenTelemetry(configuration);
```

Use a custom section when needed:

```csharp
services.AddAtyaOpenTelemetry(configuration, "Diagnostics:OpenTelemetry");
```

## Behavior

- `Observation.ServiceName` is required and is trimmed before registration.
- `Observation.ActivitySourceName` defaults to `Observation.ServiceName` when omitted.
- `Observation.MeterName` defaults to `Observation.ServiceName` when omitted.
- `ActivitySources` adds extra application `ActivitySource` names beyond the package default.
- `Meters` adds extra application `Meter` names beyond the package default.
- Options passed to `AddAtyaOpenTelemetry` are validated immediately because the OpenTelemetry providers are configured during service registration.
- Configure the package through the delegate or configuration section passed to `AddAtyaOpenTelemetry`; later `services.Configure<OpenTelemetryOptions>(...)` calls do not rebuild the OpenTelemetry logging, tracing, or metrics providers.
- Tracing and metrics are enabled by default.
- OpenTelemetry logging is disabled by default. Set `EnableLogging` to `true` to register the OpenTelemetry logging provider and export logs through configured exporters.
- Observation-layer logging is disabled by default.
- `EnableObservationLogging` registers Atya Observation logging services; it does not by itself register the OpenTelemetry logging provider.
- ASP.NET Core, HttpClient, Runtime, console exporter, and OTLP exporter registrations are opt-in.
- SqlClient instrumentation is opt-in.
- Entity Framework Core and gRPC client instrumentation packages are not referenced by this package because the upstream packages are prerelease-only. Applications that need them should reference and register those instrumentation packages directly.
- SQL command text capture is disabled by default because command text can contain sensitive data.
- The package composes `Atya.Diagnostics.Observation`; it does not define business metrics, activity names, or log catalogs.

## Identity and callback behavior

- The delegate passed to `AddAtyaOpenTelemetry` runs exactly once per registration. Its result is one snapshot that is validated, copied into `IOptions<OpenTelemetryOptions>`, and used for every provider, so a delegate that is not pure (a counter, a generated instance id) cannot make the options, the Observation identity and the OpenTelemetry resource disagree.
- `Atya.Diagnostics.Observation` owns the service identity: it normalizes and validates the service name and version and the ActivitySource and Meter names. This package only projects the registered `ObservationIdentity` into the OpenTelemetry resource and the provider source and meter names, when the providers are built. A later `services.Configure<ObservationOptions>(...)` therefore reaches the resource too.
- This package owns the OpenTelemetry-only resource enrichment: `Resource.ServiceNamespace`, `Resource.ServiceInstanceId`, `Resource.DeploymentEnvironment` and `Resource.Attributes`. `Resource.Attributes` entries named `service.name` or `service.version` are ignored: the identity cannot be overridden from the enrichment options. Set the name and version through `Observation.ServiceName` and `Observation.ServiceVersion`.

## Validation and Errors

Options are validated through `Microsoft.Extensions.Options`. Invalid options fail when options are resolved or when host startup validation runs.

- `Observation.ServiceName` cannot be null, empty, or whitespace.
- `ActivitySources` and `Meters` cannot contain null, empty, or whitespace names.
- `TraceSamplingRatio`, when set, must be between 0 and 1 inclusive.
- OTLP `Endpoint`, when set, must be an absolute `http` or `https` URI without embedded credentials (use `Headers`). Validation messages never echo the endpoint value.
- OTLP `TimeoutMilliseconds`, when set, must be greater than zero.
- OTLP `Protocol`, when set, must be a defined `OtlpExportProtocol` value such as `Grpc` or `HttpProtobuf`.
- OTLP header names cannot be empty and cannot contain `,` or `=`.
- OTLP header values cannot be null and cannot contain `,`.

## Supported Instrumentations

| Instrumentation | Pipeline | Toggle |
| --------------- | -------- | ------ |
| ASP.NET Core | Tracing and metrics | `Instrumentations.AspNetCore.Enabled` |
| HttpClient | Tracing and metrics | `Instrumentations.HttpClient.Enabled` |
| SqlClient | Tracing and metrics | `Instrumentations.SqlClient.Enabled` |
| .NET Runtime | Metrics | `Instrumentations.Runtime.Enabled` |

SQL command text capture is controlled separately:

| Setting | Effect |
| ------- | ------ |
| `Instrumentations.SqlClient.CaptureSqlText` | Adds SQL command text to database spans for SqlClient as the single current attribute `db.query.text`. |
| `Instrumentations.SqlClient.EmitLegacyStatementAttribute` | Also emits the legacy `db.statement` copy. Default `false`: since 2.2.0 the statement is recorded once, not twice. |
| `SqlTextRedactor` | `Func<string, string?>` applied to every statement before it reaches a span. Return `null` or empty to record nothing; if it throws, nothing is recorded. |

Leave SQL text capture disabled unless queries are known not to contain secrets or regulated data and telemetry access is appropriately restricted.

### Production controls

| Setting | Effect |
| ------- | ------ |
| `TraceSamplingRatio` | Records that fraction of new traces (`ParentBased(TraceIdRatioBased)`); a span whose parent was sampled follows its parent. Unset keeps the SDK default. |
| `Exporters.Otlp.TimeoutMilliseconds` | OTLP export timeout. |

### Options that do nothing

`Instrumentations.EntityFrameworkCore` and `Instrumentations.GrpcClient` have never done anything, because this package does not reference those prerelease instrumentations. They are now `[Obsolete]`; set them and nothing happens. They will be removed in the next major. Register the instrumentations in the application instead (below).

### Optional prerelease instrumentations

Entity Framework Core and gRPC client instrumentation are intentionally left to the application because their OpenTelemetry instrumentation packages are prerelease. Add and register them in the application when that risk is acceptable:

```shell
dotnet add package OpenTelemetry.Instrumentation.EntityFrameworkCore --prerelease
dotnet add package OpenTelemetry.Instrumentation.GrpcNetClient --prerelease
```

```csharp
services.AddOpenTelemetry()
    .WithTracing(tracing =>
    {
        tracing.AddEntityFrameworkCoreInstrumentation();
        tracing.AddGrpcClientInstrumentation();
    });
```

## Supported Exporters

| Exporter | Toggle | Configuration |
| -------- | ------ | ------------- |
| Console | `Exporters.Console.Enabled` | `Enabled` |
| OTLP | `Exporters.Otlp.Enabled` | `Endpoint`, `Protocol`, `Headers`, `TimeoutMilliseconds` for enabled logging, tracing, and metrics pipelines |

## Package Boundaries

| Package | Responsibility |
| ------- | -------------- |
| `Atya.Diagnostics.Logging` | Generic structured logging conventions and helpers |
| `Atya.Diagnostics.Tracing` | Generic ActivitySource, activity helpers, and trace context |
| `Atya.Diagnostics.Metrics` | Generic Meter, instruments, and metric tags |
| `Atya.Diagnostics.Observation` | Thin composition over Logging, Tracing, and Metrics |
| `Atya.Diagnostics.OpenTelemetry` | OpenTelemetry SDK setup, instrumentations, and exporters |

## Compatibility and Versioning

The package follows semantic versioning. Breaking public API or behavior changes require a major version. Release versions use stable SemVer such as `1.0.0`.

Runtime dependencies are centrally managed by the repository. Consumers should keep their own OpenTelemetry and Microsoft.Extensions package set coherent, especially in applications that already reference OpenTelemetry packages directly.

Entity Framework Core and gRPC client instrumentation currently depend on upstream OpenTelemetry prerelease instrumentation packages. Consumers that need those instrumentations should reference and register them in the application until stable upstream packages are available.

## Support and Security

Use the repository issue templates for bug reports and feature requests. Report security issues privately according to the repository `SECURITY.md`; do not disclose suspected vulnerabilities in public issues.

## Migration Notes

This is the initial 1.x package line. Future migrations will be documented in the repository `CHANGELOG.md` with any required code or configuration changes.

**2.1.0 (ATYA-066).** Behavior-correcting, no API change. The configure delegate now runs once instead of twice, and the resource and the source and meter names are taken from the one `ObservationIdentity` that Diagnostics.Observation 1.0.3 registers. Configuration that set `service.name` or `service.version` through `Resource.Attributes` must move to `Observation.ServiceName` and `Observation.ServiceVersion`; those two attribute keys are now ignored. Requires `Atya.Diagnostics.Observation` 1.0.3 or later.

**2.2.0 (ATYA-067). Upgrade note: `db.statement` is now opt-in.** With `Instrumentations.SqlClient.CaptureSqlText = true`, the SQL text used to be written twice, as `db.query.text` and as the legacy `db.statement`. It is now written once, as `db.query.text`. If a dashboard or alert still reads `db.statement`, turn the copy back on:

```csharp
options.Instrumentations.SqlClient.CaptureSqlText = true;
options.Instrumentations.SqlClient.EmitLegacyStatementAttribute = true; // or "EmitLegacyStatementAttribute": true in configuration
```

Both attributes carry the same (redacted, if `SqlTextRedactor` is set) text, so enabling the legacy copy doubles the sensitive data on each span; prefer moving readers to `db.query.text`. Also in 2.2.0: `Instrumentations.EntityFrameworkCore` and `Instrumentations.GrpcClient` are `[Obsolete]` (they never had an effect), OTLP endpoints must use http or https and must not embed credentials, and `TraceSamplingRatio`, `SqlTextRedactor` and `Exporters.Otlp.TimeoutMilliseconds` are new.

## Error Codes

This package does not define Result error codes. Invalid programmer input is rejected with standard .NET argument exceptions through `Atya.Foundation.Guards`.

Option validation failures are reported as an `OptionsValidationException` listing every failure at host startup, not as Result error codes; see "Validation and Errors" above.

## Why These Dependencies

- `Atya.Diagnostics.Observation` supplies the shared service identity that becomes the OpenTelemetry resource.
- `OpenTelemetry`, `OpenTelemetry.Extensions.Hosting` and the OTLP and Console exporters are the SDK this package configures.
- `OpenTelemetry.Instrumentation.AspNetCore`, `.Http`, `.Runtime` and `.SqlClient` back the instrumentation toggles. Entity Framework Core and gRPC instrumentation are deliberately not referenced (their packages are prerelease); register them in the application.
- `Microsoft.Extensions.Configuration.Abstractions`/`Binder` and `Microsoft.Extensions.Options` bind and validate the options; `Atya.Foundation.Guards` validates public entry points.

Note that the instrumentation packages bring `Microsoft.AspNetCore.App` into the dependency graph (a framework reference), so this package suits ASP.NET Core and Generic Host applications.

## Links

- NuGet: https://www.nuget.org/packages/Atya.Diagnostics.OpenTelemetry
- Repository: https://github.com/AtyaLibraries/Atya/tree/main/packages/Diagnostics/OpenTelemetry
- Samples: https://github.com/AtyaLibraries/Atya/tree/main/packages/Diagnostics/OpenTelemetry/samples
- License: https://github.com/AtyaLibraries/Atya/blob/main/packages/Diagnostics/OpenTelemetry/LICENSE
