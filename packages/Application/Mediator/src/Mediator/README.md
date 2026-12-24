# Atya.Application.Mediator

Source-generated, reflection-free mediator contracts and dispatch for .NET applications.

[![NuGet Version](https://img.shields.io/nuget/v/Atya.Application.Mediator?style=for-the-badge&logo=nuget&logoColor=white&label=NuGet&color=512BD4)](https://www.nuget.org/packages/Atya.Application.Mediator)
[![Downloads](https://img.shields.io/nuget/dt/Atya.Application.Mediator?style=for-the-badge&logo=nuget&logoColor=white&label=Downloads&color=512BD4)](https://www.nuget.org/packages/Atya.Application.Mediator)
![.NET 10.0](https://img.shields.io/badge/.NET_10.0-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)
[![License: MIT](https://img.shields.io/badge/License-MIT-512BD4?style=for-the-badge)](https://github.com/AtyaLibraries/Atya/blob/main/packages/Application/Mediator/LICENSE)

## Overview

`Atya.Application.Mediator` provides a small application-layer mediator for codebases that want explicit request and handler contracts without runtime assembly scanning. Handlers return `Result` or `Result<T>` so expected application outcomes stay in the Atya Results model instead of exceptions or framework-specific response objects.

The package is intentionally narrow: it owns request dispatch, compile-time handler registration, DI wiring, and an opt-in pipeline-behavior seam. Validation, ProblemDetails mapping, endpoint filters, persistence and notifications stay outside it.

## Features

- Result-first request contracts for commands and queries.
- Inference-friendly `await mediator.Send(query)` call sites.
- Source-generated `services.AddAtyaMediator()` registration for compile-time-discovered handlers.
- Reflection-free runtime dispatch through frozen runtime-type lookup tables.
- Handlers are discovered whether they are classes or records, and every `IRequestHandler<>` interface of a type is registered.
- Explicit handler lifetimes (`Transient` by default, `Scoped` or `Singleton` via `[MediatorHandlerLifetime]`).
- Compile-time diagnostics `ATYAMEDIATOR001`-`005` for duplicate, open generic, inaccessible, conflicting-lifetime and abstract handlers.
- Manual `MediatorRegistrationBuilder` registration as an escape hatch.

## Installation

```bash
dotnet add package Atya.Application.Mediator
```

```powershell
Install-Package Atya.Application.Mediator
```

```xml
<PackageReference Include="Atya.Application.Mediator" Version="<latest-stable>" />
```

## MediatR Migration Guide

The intended migration path keeps the call site familiar while making registration compile-time generated and results explicit:

```csharp
using Atya.Application.Mediator;
using Atya.Foundation.Results;
using Microsoft.Extensions.DependencyInjection;

ServiceCollection services = new();
services.AddAtyaMediator();

using ServiceProvider provider = services.BuildServiceProvider();
IMediator mediator = provider.GetRequiredService<IMediator>();

Result<CustomerSummary> result = await mediator.Send(new GetCustomer(customerId));
```

Define requests and handlers with Atya contracts:

```csharp
public sealed record class GetCustomer(Guid CustomerId) : IRequest<CustomerSummary>;

public sealed class GetCustomerHandler : IRequestHandler<GetCustomer, CustomerSummary>
{
    public ValueTask<Result<CustomerSummary>> Handle(GetCustomer request, CancellationToken cancellationToken)
    {
        CustomerSummary summary = new(request.CustomerId, "Atya");

        return ValueTask.FromResult(Result.Success(summary));
    }
}

public sealed record class CustomerSummary(Guid CustomerId, string Name);
```

The source generator discovers concrete handlers during compilation and emits the handler registrations behind `AddAtyaMediator()`. No assembly scanning is performed at startup.

## Quick Start

```csharp
using Atya.Application.Mediator;
using Atya.Foundation.Results;
using Microsoft.Extensions.DependencyInjection;

ServiceCollection services = new();
services.AddAtyaMediator();

using ServiceProvider provider = services.BuildServiceProvider();
IMediator mediator = provider.GetRequiredService<IMediator>();

Result<string> result = await mediator.Send(new CreateGreeting("Atya"));

Console.WriteLine(result.IsSuccess ? result.Value : result.Error.Message);

public sealed record class CreateGreeting(string Name) : IRequest<string>;

public sealed class CreateGreetingHandler : IRequestHandler<CreateGreeting, string>
{
    public ValueTask<Result<string>> Handle(CreateGreeting request, CancellationToken cancellationToken) =>
        ValueTask.FromResult(Result.Success($"Hello, {request.Name}."));
}
```

## Contracts

Use `IRequest` for commands that return only success or failure:

```csharp
public sealed record class ArchiveOrder(Guid OrderId) : IRequest;

public sealed class ArchiveOrderHandler : IRequestHandler<ArchiveOrder>
{
    public ValueTask<Result> Handle(ArchiveOrder request, CancellationToken cancellationToken)
    {
        return ValueTask.FromResult(Result.Success());
    }
}
```

Use `IRequest<TResponse>` for queries or commands with a value:

```csharp
public sealed record class GetOrder(Guid OrderId) : IRequest<OrderSummary>;

public sealed class GetOrderHandler : IRequestHandler<GetOrder, OrderSummary>
{
    public ValueTask<Result<OrderSummary>> Handle(GetOrder request, CancellationToken cancellationToken)
    {
        return ValueTask.FromResult(Result.Success(new OrderSummary(request.OrderId)));
    }
}

public sealed record class OrderSummary(Guid OrderId);
```

## Sending Requests

Use inference-friendly overloads for normal call sites:

```csharp
Result archive = await mediator.Send(new ArchiveOrder(orderId));
Result<OrderSummary> order = await mediator.Send(new GetOrder(orderId));
```

The two-generic overloads remain available as explicit fast paths:

```csharp
Result archive = await mediator.Send<ArchiveOrder>(new ArchiveOrder(orderId));
Result<OrderSummary> order = await mediator.Send<GetOrder, OrderSummary>(new GetOrder(orderId));
```

Missing handlers are configuration errors. `IMediator.Send` throws `InvalidOperationException` naming the request type and the registration fix when no handler is registered. Missing and duplicate registrations are treated consistently as configuration failures, not Result failures.

## Registration

In normal applications, call the generated one-line registration:

```csharp
services.AddAtyaMediator();
```

The package includes a Roslyn source generator packaged as an analyzer asset. It discovers concrete `IRequestHandler<TRequest>` and `IRequestHandler<TRequest,TResponse>` implementations at compile time and emits deterministic registration code. If more than one handler targets the same request/response shape, the generator reports `ATYAMEDIATOR001` as a compile-time error.

### Handler lifetimes

Handlers are `Transient` unless annotated. `IMediator` is scoped and cheap: resolving it constructs no handlers, and each `Send` resolves exactly one handler from the current scope, whose container owns its disposal.

```csharp
[MediatorHandlerLifetime(MediatorHandlerLifetime.Scoped)]
public sealed class GetOrderHandler : IRequestHandler<GetOrder, OrderSummary> { /* ... */ }
```

A type that implements several handler interfaces is registered once under its concrete type with one lifetime; each interface is forwarded to that registration, so a scoped handler is one instance per scope across all of its interfaces. Do not combine conflicting `[MediatorHandlerLifetime]` attributes on one type (`ATYAMEDIATOR004`).

### Generator diagnostics

| Id | Severity | Meaning |
|---|---|---|
| `ATYAMEDIATOR001` | Error | More than one handler for a request/response shape |
| `ATYAMEDIATOR002` | Error | Open generic handler (close it or register it manually) |
| `ATYAMEDIATOR003` | Error | Handler not accessible from generated code (private or private nested) |
| `ATYAMEDIATOR004` | Error | Conflicting lifetime attributes on one handler |
| `ATYAMEDIATOR005` | Warning | Abstract or static type implementing a handler interface is skipped |

Manual registration remains available for tests and advanced composition:

```csharp
services.AddAtyaMediator(builder =>
{
    builder.AddRequestHandler<ArchiveOrder, ArchiveOrderHandler>();
    builder.AddRequestHandler<GetOrder, OrderSummary, GetOrderHandler>();
});
```

Manual registration takes an optional lifetime: `builder.AddRequestHandler<GetOrder, OrderSummary, GetOrderHandler>(MediatorHandlerLifetime.Scoped)`. It uses the same runtime dispatch as generated registration. The runtime does not scan assemblies.

## Pipeline Behaviors

`IMediatorBehavior<TRequest, TResponse>` wraps the handler of a typed request, so validation, idempotency, logging and metrics compose around handlers without the handlers knowing. It is opt-in: a request with no registered behavior is dispatched exactly as before.

```csharp
public sealed class LoggingBehavior<TRequest, TResponse>(ILogger<LoggingBehavior<TRequest, TResponse>> logger)
    : IMediatorBehavior<TRequest, TResponse>
    where TRequest : class, IRequest<TResponse>
{
    public async ValueTask<Result<TResponse>> Handle(
        TRequest request, MediatorNext<TResponse> continuation, CancellationToken cancellationToken)
    {
        logger.LogInformation("Handling {Request}", typeof(TRequest).Name);
        Result<TResponse> result = await continuation();
        logger.LogInformation("Handled {Request}: {Outcome}", typeof(TRequest).Name, result.IsSuccess ? "ok" : result.Error.Code);
        return result;
    }
}

// Open generic: wraps every typed request.
services.AddTransient(typeof(IMediatorBehavior<,>), typeof(LoggingBehavior<,>));

// Closed, reflection-free: wraps one request type.
services.AddAtyaMediator(builder => builder.AddBehavior<CreateOrder, OrderId, ValidationBehavior>());
```

- Behaviors run in dependency-injection registration order; the first registered is the outermost.
- A behavior short-circuits by returning a result without calling `continuation`; for validation, return `Result.Failure<TResponse>(...)`. An exception it throws propagates to the caller.
- Lifetimes follow the registration (`AddBehavior` takes a `MediatorHandlerLifetime`; scoped behaviors share state within the `IMediator` scope).
- Behaviors apply to typed requests (`IRequest<TResponse>`); untyped `IRequest` requests are not wrapped.
- The package ships the seam only. `ValidationBehavior` and `LoggingBehavior` are samples, not packages: see `samples/Mediator.Samples.Console`.

The chain is built from statically typed generic dispatchers, with no reflection. Benchmarks (`MediatorBehaviorBenchmarks`) compare 0, 1 and 3 behaviors.

## Deliberate Omissions

The package deliberately does not include notifications or streaming requests.

**Notifications are a non-goal** (ATYA-064). Publish/subscribe fan-out is a messaging concern: publish a message through `Atya.Messaging.Abstractions` (`Atya.Messaging.InMemory` for tests and local use) and let each consumer handle it, rather than adding a second, competing publish mechanism to the mediator. Request/response with exactly one handler is the whole mediator contract.

## Migrating from 1.x to 2.0

- Handlers that 1.x silently skipped now register: handlers declared as `record` types, and the second and later `IRequestHandler<>` interface of a type. If you registered those by hand, remove the manual call; a manual duplicate throws at registration with the type named.
- `IMediatorRequestDispatcher` and `IMediatorResponseDispatcher` are no longer public (they were `EditorBrowsable.Never`). Code that implemented or referenced them must stop.
- `MediatorRegistrationBuilder.AddRequestHandler` gained an optional `lifetime` parameter (a binary-breaking signature change; recompile).
- `IMediator` is still scoped, but resolving it no longer constructs every handler and holds them for the scope.
- Handlers remain `Transient` unless annotated or registered with a lifetime.

## Error Codes

This package does not define Result error codes: a handler returns its own `Result`/`Result<T>` failures. Dispatching a request that has no registered handler throws `InvalidOperationException` naming the request type, and invalid arguments are rejected with standard .NET argument exceptions through `Atya.Foundation.Guards`.

## Why These Dependencies

- `Atya.Foundation.Guards` validates public entry points and configuration arguments.
- `Atya.Foundation.Results` is the package's expected-outcome model.
- `Microsoft.Extensions.DependencyInjection.Abstractions` provides the DI registration surface without forcing a concrete container.

The Roslyn source generator is packaged as an analyzer asset and does not add runtime dependencies to consuming applications.

## Compatibility

Targets `net10.0`.

## Testing

```bash
dotnet test
```

## Benchmarks

Benchmarks live in `benchmarks/Mediator.Benchmarks`.

```bash
dotnet run --project benchmarks/Mediator.Benchmarks/Mediator.Benchmarks.csproj -c Release -- --list flat
```

## License

Released under the MIT license. See [LICENSE](https://github.com/AtyaLibraries/Atya/blob/main/packages/Application/Mediator/LICENSE).

## Links

- [NuGet package](https://www.nuget.org/packages/Atya.Application.Mediator)
- [Source repository](https://github.com/AtyaLibraries/Atya/tree/main/packages/Application/Mediator)
- [Atya Libraries](https://github.com/AtyaLibraries)
