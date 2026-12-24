# Atya.Diagnostics.Logging

Provider-agnostic structured logging helpers for .NET applications.

## Installation

```bash
dotnet add package Atya.Diagnostics.Logging
```

## Target framework

This package targets `net10.0`.

## What this package provides

- Structured scope helpers for correlation, request, trace, user, tenant, operation, entity, and custom properties.
- Common logging event identifiers for operation, validation, retry, dependency, missing resource, and unexpected exception events.
- `LoggerMessage.Define`-based extension methods for common structured log messages.
- Dependency injection registration for package-owned logging services.

This package builds on `Microsoft.Extensions.Logging`. It does not configure a concrete logging provider, OpenTelemetry exporter, sink, or storage integration.

## Quick start

```csharp
using Atya.Diagnostics.Logging.Context;
using Atya.Diagnostics.Logging.DependencyInjection;
using Atya.Diagnostics.Logging.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

var services = new ServiceCollection();

services.AddLogging(builder => builder.AddConsole());
services.AddAtyaLogging();

using ServiceProvider provider = services.BuildServiceProvider();
ILogger<Program> logger = provider.GetRequiredService<ILogger<Program>>();

using IDisposable correlationScope = logger.BeginCorrelationScope("corr-123");
using IDisposable tenantScope = logger.BeginTenantScope("tenant-1");
using IDisposable operationScope = logger.BeginOperationScope("ProcessOrder", "corr-123");

logger.LogOperationStarted("ProcessOrder", 1001);

try
{
    logger.LogRetryAttempt("ChargePayment", attemptNumber: 1, maxAttempts: 3);
    logger.LogOperationCompleted("ProcessOrder", 1001);
}
catch (Exception exception)
{
    logger.LogDependencyFailure(exception, "PaymentGateway", 1001);
    logger.LogOperationFailed(exception, "ProcessOrder", 1001);
}
```

## Custom scopes

```csharp
using Atya.Diagnostics.Logging.Context;

using IDisposable scope = logger.BeginPropertyScope(
    new[]
    {
        new LogContextProperty(KnownLogPropertyNames.UserId, "user-1"),
        new LogContextProperty("Feature", "Checkout")
    });
```

Blank property names are ignored when a `LogScopeState` is created from key/value pairs. Named scope helpers throw for null, empty, or whitespace identifiers.

### Using the registered scope-state factory

`AddAtyaLogging()` registers `ILogScopeStateFactory` (default: `DefaultLogScopeStateFactory`). Every scope helper builds its state through a factory, so replacing the registration changes the state of every scope. An `ILogger` carries no service provider, so the helpers that are called without a factory use `DefaultLogScopeStateFactory.Instance`; to use the registered factory, inject it and pass it:

```csharp
public sealed class OrderHandler(ILogger<OrderHandler> logger, ILogScopeStateFactory scopeStates)
{
    public void Handle(string correlationId)
    {
        using IDisposable scope = logger.BeginCorrelationScope(scopeStates, correlationId);
        // every Begin...Scope helper has an overload that takes the factory right after the logger
    }
}
```

Behavior notes: blank property names are still ignored (rejecting them would be a breaking change and is proposed for the next major); event ids are owned by `LoggingEventIds` in ranges of 100 per area (see `docs/TELEMETRY-POLICY.md` in the repository).

## Exceptions

The `ILogger` extension methods never throw. A null logger or a disabled log level is a no-op, and a missing or blank name, reason or exception is replaced by a placeholder (`UnknownOperation`, `UnknownDependency`, `UnknownResource`, `Unspecified`) so that logging inside a `catch` block can never replace the exception being handled. `LogRetryAttempt` logs the supplied attempt numbers as given.

## Versioning

Stable releases use SemVer package versions derived from `vMAJOR.MINOR.PATCH` release tags.

## Error Codes

This package does not define Result error codes. Invalid programmer input is rejected with standard .NET argument exceptions through `Atya.Foundation.Guards`.

## Why These Dependencies

- `Atya.Foundation.Guards` validates public entry points.
- `Microsoft.Extensions.Logging.Abstractions` is the logging contract the scope helpers extend; no logging provider is chosen for you.
- `Microsoft.Extensions.DependencyInjection.Abstractions` provides the registration surface without forcing a container.

## Links

- NuGet: https://www.nuget.org/packages/Atya.Diagnostics.Logging
- Repository: https://github.com/AtyaLibraries/Atya/tree/main/packages/Diagnostics/Logging
- Samples: https://github.com/AtyaLibraries/Atya/tree/main/packages/Diagnostics/Logging/samples
- License: https://github.com/AtyaLibraries/Atya/blob/main/packages/Diagnostics/Logging/LICENSE
