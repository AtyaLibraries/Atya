# Atya.Messaging.InMemory

In-memory messaging transport for tests, local development, and contract validation in Atya services.

[![NuGet Version](https://img.shields.io/nuget/v/Atya.Messaging.InMemory?style=for-the-badge&logo=nuget&logoColor=white&label=NuGet&color=512BD4)](https://www.nuget.org/packages/Atya.Messaging.InMemory)
[![Downloads](https://img.shields.io/nuget/dt/Atya.Messaging.InMemory?style=for-the-badge&logo=nuget&logoColor=white&label=Downloads&color=512BD4)](https://www.nuget.org/packages/Atya.Messaging.InMemory)
![.NET 10.0](https://img.shields.io/badge/.NET_10.0-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)
[![License: MIT](https://img.shields.io/badge/License-MIT-512BD4?style=for-the-badge)](https://github.com/AtyaLibraries/Atya/blob/main/packages/Messaging/InMemory/LICENSE)

## Overview

`Atya.Messaging.InMemory` is a small in-process transport that implements the `Atya.Messaging.Abstractions` publisher and consumer registry contracts. It is intended for tests, local development, samples, and contract validation before a durable or broker-backed transport is introduced.

The bus stores accepted envelopes in memory and delivers them to subscribed consumers in registration order.

## Features

- `InMemoryMessageBus<TMessage>` implements publishing and consumer registration.
- `DelegateMessageConsumer<TMessage>` adapts a delegate to the consumer contract.
- The newest accepted envelopes are retained for assertions, bounded by `HistoryLimit` (default 10,000).
- Subscriptions can be removed through `IMessageSubscription`.
- No broker, hosting, serializer, or dependency injection dependency.

## Semantics

This transport is for tests, local development, and contract validation. It is not durable and not a broker: nothing survives the process, and there is no retry, redelivery, or back-pressure.

- **Acceptance.** `PublishAsync` throws `OperationCanceledException` before accepting if the token is already cancelled. An accepted message is appended to the history and a snapshot of the current consumers is taken; both happen before any consumer runs.
- **Delivery.** The consumers in the snapshot are invoked one at a time, in registration order, on the publisher's own call: `PublishAsync` completes after the last consumer returns. Cancellation is checked before each consumer.
- **Failures.** If a consumer throws, the exception propagates to the publisher and the consumers after it are not invoked for that message. The message stays in the history, because it was already accepted.
- **Subscriptions** added or removed while a message is being delivered affect the next publish only.
- **Concurrency.** Publishes from different threads are safe but are not serialised: their deliveries may interleave, and no cross-publisher order is promised. Within one publish the order is as above.
- **Re-entrancy.** A consumer may publish to the same bus; the nested publish is delivered depth-first inside the outer call, so awaiting it does not deadlock.
- **History.** `PublishedMessages` is a bounded window of the newest `HistoryLimit` accepted messages, oldest first, so a long-lived host never grows it without limit. Pass a different limit to the constructor, and call `Clear()` to drop the retained history (subscriptions are kept).

```csharp
var bus = new InMemoryMessageBus<string>(historyLimit: 500);
```

## Installation

```bash
dotnet add package Atya.Messaging.InMemory
```

```powershell
Install-Package Atya.Messaging.InMemory
```

```xml
<PackageReference Include="Atya.Messaging.InMemory" Version="<latest-stable>" />
```

## Quick Start

<!-- compile -->
```csharp
using Atya.Messaging.Abstractions;
using Atya.Messaging.InMemory;

var bus = new InMemoryMessageBus<string>();

await bus.SubscribeAsync(
    new DelegateMessageConsumer<string>((envelope, _) =>
    {
        Console.WriteLine(envelope.Message);
        return ValueTask.CompletedTask;
    }));

await bus.PublishAsync(
    "customer.created",
    new MessagePublishOptions(messageId: "message-1", correlationId: "correlation-1"));
```

## Feature Tour

Assert published messages in a test:

```csharp
using Atya.Messaging.InMemory;

var bus = new InMemoryMessageBus<string>();

await bus.PublishAsync("customer.created");

Console.WriteLine(bus.PublishedMessages[0].Message);
```

Remove a consumer:

```csharp
using Atya.Messaging.InMemory;

var bus = new InMemoryMessageBus<string>();
var subscription = await bus.SubscribeAsync(
    new DelegateMessageConsumer<string>((_, _) => ValueTask.CompletedTask));

await subscription.UnsubscribeAsync();
```

## Error Codes

This package does not define Result error codes. Invalid programmer input is rejected with standard .NET argument exceptions through `Atya.Foundation.Guards`.

## Why These Dependencies

- `Atya.Messaging.Abstractions` provides the publisher, consumer, subscription, and envelope contracts.
- `Atya.Foundation.Guards` provides consistent argument validation for public entry points.

## Links

- Repository: https://github.com/AtyaLibraries/Atya/tree/main/packages/Messaging/InMemory
- NuGet: https://www.nuget.org/packages/Atya.Messaging.InMemory
- Samples: https://github.com/AtyaLibraries/Atya/tree/main/packages/Messaging/InMemory/samples
- License: https://github.com/AtyaLibraries/Atya/blob/main/packages/Messaging/InMemory/LICENSE
