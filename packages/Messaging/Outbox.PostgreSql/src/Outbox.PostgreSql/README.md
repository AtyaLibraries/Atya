# Atya.Messaging.Outbox.PostgreSql

A durable PostgreSQL store for the [`Atya.Messaging.Outbox`](https://github.com/AtyaLibraries/Atya/tree/main/packages/Messaging/Outbox) contracts. It implements `IOutboxStore` over plain ADO.NET (`System.Data.Common.DbDataSource`), so it works with EF Core, Dapper and raw Npgsql alike and adds no third-party runtime dependency.

## Installation

```powershell
dotnet add package Atya.Messaging.Outbox.PostgreSql
```

Targets `net10.0`. Supports PostgreSQL 15 and later (tested on 15 and 18).

## Quick Start

<!-- compile -->
```csharp
using Atya.Messaging.Outbox.PostgreSql;
using Microsoft.Extensions.DependencyInjection;

// 1. The migration script for the "orders" schema, version 1. Apply it with your own migration tool.
string script = PostgresOutboxSchema.GetScript("orders", version: 1);
Console.WriteLine($"Schema script: {script.Length} characters");

// 2. Register the store. The delegate returns the transaction your unit of work currently holds
//    (an EF Core app returns db.Database.CurrentTransaction?.GetDbTransaction()); a relay-only
//    host returns null. The store resolves the DbDataSource your PostgreSQL driver registers.
var services = new ServiceCollection();
services.AddAtyaPostgresOutboxStore(_ => null, options => options.Schema = "orders");

Console.WriteLine(services.Any(d => d.ServiceType == typeof(PostgresOutboxStore))
    ? "Store registered."
    : "Store missing.");
```

The sections below show the migration, the transactional write and the relay wiring in full.

## Create the schema

The package ships versioned, idempotent SQL scripts. Apply them with your own migration tool; a published script never changes, and a schema change ships as a new script version.

```csharp
// EF Core: a hand-written migration (the outbox table is not part of the EF model).
migrationBuilder.Sql(PostgresOutboxSchema.GetScript("orders", version: 1));

// DbUp, Flyway, psql: save PostgresOutboxSchema.GetScript(schema, version) as a migration file.
// Tests and development only: PostgresOutboxSchema.ApplyAsync(dataSource, "orders") (needs DDL rights).
```

The schema name is configurable (default `atya`) and must be a lower-case identifier, so it fits one-schema-per-module setups. Table and column names are fixed. `COMMENT ON TABLE ... IS 'atya:outbox:v1'` records the applied script version.

## Register

```csharp
services.AddNpgsqlDataSource(connectionString);   // registers DbDataSource
services.AddDbContext<OrdersDb>((sp, o) => o.UseNpgsql(sp.GetRequiredService<NpgsqlDataSource>()));
services.AddAtyaPostgresOutboxStore(
    sp => sp.GetRequiredService<OrdersDb>().Database.CurrentTransaction?.GetDbTransaction(),
    o => o.Schema = "orders");
```

The store is **scoped** because its transaction delegate belongs to the request's unit of work. A relay-only host passes `_ => null` and resolves the store in a scope per pass. Registration uses plain `Add*`, so a later call replaces an earlier one.

## Write inside your transaction

`AddAsync` runs on the caller's transaction, so the outbox row commits or rolls back with your business data:

```csharp
await using var tx = await db.Database.BeginTransactionAsync(ct);
db.Orders.Add(order);
await db.SaveChangesAsync(ct);
await publisher.PublishAsync(new OrderPlaced(order.Id), cancellationToken: ct);   // same transaction
await tx.CommitAsync(ct);
```

With `RequireTransaction = true` (the default) the insert throws if no transaction is current. This catches EF Core's implicit `SaveChanges` transaction, which is invisible to the store. With `EnableRetryOnFailure`, run the block inside `db.Database.CreateExecutionStrategy().ExecuteAsync(...)`. A duplicate id is an `ArgumentException`; PostgreSQL has then aborted the caller's transaction.

## How delivery is arbitrated

- **Claim** is one statement using `FOR UPDATE SKIP LOCKED`: concurrent relays never receive the same row, and expired claims are reclaimed by the same statement (no recovery job).
- Every later transition (`MarkPublished`, `MarkFailed`, `Renew`) is a compare-and-set on the claim token. A stale relay gets `ClaimLost` and changes nothing.
- Time always comes from the `TimeProvider` you give the store and is sent as a parameter; the database clock is never read. Keep the lease much longer than the clock skew between hosts (default relay lease: 2 minutes).
- `IsEphemeral` is `false`.

## Failed rows

The relay decides which failures are terminal; the store records them as `status = 2` and never claims them again. List and requeue them with SQL:

```sql
SELECT id, contract_name, attempt_count, last_failure_type, last_failure_description FROM orders.outbox_messages WHERE status = 2;
UPDATE orders.outbox_messages SET status = 0, attempt_count = 0, next_attempt_at = now() WHERE id = 'the-id' AND status = 2;
```

## Cleanup

`PostgresOutboxStore.PurgeAsync(new PostgresOutboxPurge(PublishedRetention: TimeSpan.FromDays(7)))` deletes published rows older than the retention in batches (failed rows only when `FailedRetention` is set). The store has no timer: call it from a periodic job (for example `Atya.Hosting.BackgroundServices`). For very high volume, tune autovacuum on the table.

## Error Codes

The store defines no Result error codes. Invalid arguments are rejected with standard .NET argument exceptions: an invalid `Schema` (not a lower-case PostgreSQL identifier) throws `ArgumentException`, and an unknown script `version` throws `ArgumentOutOfRangeException`. With `RequireTransaction = true`, `AddAsync` throws `InvalidOperationException` when no transaction is current. Delivery outcomes are not errors: a stale relay receives `ClaimLost` from the store, and the relay decides which failures are terminal (see `Atya.Messaging.Outbox`).

## Why these dependencies

`Atya.Messaging.Outbox` (the contract), `Atya.Foundation.Guards`, and `Microsoft.Extensions.DependencyInjection.Abstractions` for the registration extension. There is no Npgsql or EF Core dependency: you bring your own `DbDataSource`.

## Links

- NuGet: https://www.nuget.org/packages/Atya.Messaging.Outbox.PostgreSql
- Repository: https://github.com/AtyaLibraries/Atya/tree/main/packages/Messaging/Outbox.PostgreSql
- License: https://github.com/AtyaLibraries/Atya/blob/main/packages/Messaging/Outbox.PostgreSql/LICENSE

## License

MIT.
