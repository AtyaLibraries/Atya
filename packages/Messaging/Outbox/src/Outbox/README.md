# Atya.Messaging.Outbox

Transactional outbox store and relay primitives for reliable Atya messaging.

[![NuGet](https://img.shields.io/nuget/v/Atya.Messaging.Outbox)](https://www.nuget.org/packages/Atya.Messaging.Outbox)
[![Build](https://github.com/AtyaLibraries/Atya/actions/workflows/ci.yml/badge.svg?branch=development)](https://github.com/AtyaLibraries/Atya/actions)

## Overview

`Atya.Messaging.Outbox` captures messages in an outbox store through the existing `IMessagePublisher<TMessage>` contract, then relays pending messages through a transport publisher later. The package includes contracts, serialization helpers, an in-memory store for tests and simple hosts, and a relay that preserves message id, correlation id, headers, and runtime message type. Delivery uses atomic claims with leases, backoff and sanitized failure diagnostics; failures that exhaust the attempt budget are marked `Failed`.

Entity Framework and broker-specific providers are intentionally out of scope for this package.

## Installation

```bash
dotnet add package Atya.Messaging.Outbox
```

## Quick Start

```csharp
using Atya.Messaging.Abstractions;
using Atya.Messaging.Outbox;

var registry = new OutboxContractRegistry().Register<OrderSubmitted>("orders.submitted", schemaVersion: 1);
var store = new InMemoryOutboxStore(TimeProvider.System);
var outboxPublisher = new OutboxPublisher<OrderSubmitted>(store, TimeProvider.System, new OutboxMessageSerializer(registry));

await outboxPublisher.PublishAsync(
    new OrderSubmitted("order-123"),
    new MessagePublishOptions(messageId: "message-123", correlationId: "correlation-123"));

IMessagePublisher transportPublisher = /* adapter implemented by a transport package */;
var relay = new OutboxRelay(store, transportPublisher, TimeProvider.System, registry, new OutboxRelayOptions());
OutboxRelayResult result = await relay.PublishPendingAsync();

public sealed record OrderSubmitted(string OrderId);
```

## Public Surface

- `IOutboxStore` stores messages and arbitrates delivery: `ClaimAsync` atomically claims a batch under one `OutboxClaimToken` and lease; `RenewAsync`, `MarkPublishedAsync` and `MarkFailedAsync` are compare-and-set on the token and return `OutboxTransition` (`Applied`, `ClaimLost`, `NotFound`). Durable implementations must make `AddAsync` participate in the caller's transaction.
- `OutboxMessage` carries a contract name and schema version (never a CLR type name), `NextAttemptAt`, claim owner/token/expiry and a sanitized `LastFailure`. `OutboxMessageStatus` has `Pending`, `Claimed`, `Published` and terminal `Failed`.
- `OutboxContractRegistry` maps `("orders.submitted", 1)` to a type by dictionary lookup; there is no `Type.GetType` fallback and the registry is frozen on first use. Upcasters are not provided: an unknown name or version is a terminal failure.
- `OutboxRelay` claims, renews the lease when under half remains, publishes, and acknowledges. Failures back off as `min(Max, Initial * Factor^(attempt-1))` with `JitterFactor` jitter (set 0 in tests). Unknown contracts and undeserializable payloads are terminal immediately; other failures are terminal after `MaxAttempts`.
- `OutboxFailure` persists the exception type, a bounded and redacted description (type name only unless `DescribeFailure` supplies more) and a handle under which the full exception is logged. No stack trace is persisted.
- `InMemoryOutboxStore` is an ephemeral, single-process store for tests and contract exercises. It is not a production outbox and does not enlist in transactions; for a durable PostgreSQL store that joins your transaction see [`Atya.Messaging.Outbox.PostgreSql`](https://github.com/AtyaLibraries/Atya/tree/main/packages/Messaging/Outbox.PostgreSql); the contract is the `OutboxStoreConformanceTests` suite.

## Delivery guarantee

Delivery is at least once. If acknowledging fails after a successful publish, no failure is recorded: the lease lapses and the message is sent again. Pair consumers with the Idempotency package keyed on the message id.

## Hosting recipe

Run the relay on `PeriodicBackgroundService` from `Atya.Hosting.BackgroundServices` 2.0 (a recipe, not a package): derive a worker whose `ExecuteIterationAsync` calls `relay.PublishPendingAsync(cancellationToken)`, register it with `AddAtyaBackgroundService<RelayWorker>(o => o.Interval = TimeSpan.FromSeconds(2))`, and note that failures inside the relay are recorded per message, not thrown.

## Migrating from 1.x to 2.0

- Breaking for store implementers (claim-based contract), for code constructing `OutboxRelay` (takes `TimeProvider`, a registry and options) and for stored data.
- Register every message type with a contract name; rows written by 1.x carry assembly-qualified names. No mapping helper is shipped (no durable store exists yet), so 1.x pending rows become terminal "unknown contract" failures.
- `OutboxMessage.LastError` became `LastFailure`; `OutboxMessageSerializer.ResolveMessageType` was removed; `Atya.Foundation.Time` is no longer used.
- Last compatible version: 1.0.0.

## Testing

```bash
dotnet test
```

## Benchmarks

```bash
dotnet run -c Release --project benchmarks/Outbox.Benchmarks
```

## License

MIT. See [LICENSE](https://github.com/AtyaLibraries/Atya/blob/main/packages/Messaging/Outbox/LICENSE).
