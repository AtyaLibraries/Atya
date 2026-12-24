# Atya.Application.Idempotency.PostgreSql

A durable PostgreSQL store for the [`Atya.Application.Idempotency`](https://github.com/AtyaLibraries/Atya/tree/main/packages/Application/Idempotency) contracts. It implements `IIdempotencyStore` over plain ADO.NET (`System.Data.Common.DbDataSource`), so it works with EF Core, Dapper and raw Npgsql alike and adds no third-party runtime dependency.

## Installation

```powershell
dotnet add package Atya.Application.Idempotency.PostgreSql
```

Targets `net10.0`. Supports PostgreSQL 15 and later (tested on 15 and 18).

## Quick Start

<!-- compile -->
```csharp
using Atya.Application.Idempotency.PostgreSql;
using Microsoft.Extensions.DependencyInjection;

// 1. The migration script for the "orders" schema, version 1. Apply it with your own migration tool.
string script = PostgresIdempotencySchema.GetScript("orders", version: 1);
Console.WriteLine($"Schema script: {script.Length} characters");

// 2. Register the store. It resolves the DbDataSource your PostgreSQL driver registers
//    (for example services.AddNpgsqlDataSource(connectionString)).
var services = new ServiceCollection();
services.AddAtyaPostgresIdempotencyStore(options => options.Schema = "orders");

Console.WriteLine(services.Any(d => d.ServiceType == typeof(PostgresIdempotencyStore))
    ? "Store registered."
    : "Store missing.");
```

Use the store through `IdempotentExecutor` from `Atya.Application.Idempotency` (see "Register" below). The rest of this page explains the schema, the semantics and the cleanup.

## Create the schema

The package ships versioned, idempotent SQL scripts. Apply them with your own migration tool; a published script never changes, and a schema change ships as a new script version.

```csharp
migrationBuilder.Sql(PostgresIdempotencySchema.GetScript("orders", version: 1));   // EF Core migration
// Tests and development only: PostgresIdempotencySchema.ApplyAsync(dataSource, "orders") (needs DDL rights).
```

The schema name is configurable (default `atya`) and must be a lower-case identifier. `COMMENT ON TABLE ... IS 'atya:idempotency:v1'` records the applied script version. The outbox and idempotency tables have distinct names and can share one schema.

## Register

```csharp
services.AddNpgsqlDataSource(connectionString);   // registers DbDataSource
services.AddAtyaPostgresIdempotencyStore(o => o.Schema = "orders");
services.AddSingleton(sp => new IdempotentExecutor(sp.GetRequiredService<IIdempotencyStore>(), TimeProvider.System));
```

The store is a singleton: it is stateless over the `DbDataSource`. Registration uses plain `Add*`, so a later call replaces an earlier one.

## How it works

- `TryBegin` is one `INSERT ... ON CONFLICT DO UPDATE ... WHERE expired` statement, so exactly one concurrent caller owns a key. An expired lease or ended replay window is taken over by exactly one racer.
- `Complete`, `Renew` and `Abandon` are compare-and-set on the key and its fence; a superseded owner gets `Superseded` and changes nothing. A late completion by an expired owner that nobody superseded is accepted.
- Time always comes from the `TimeProvider` you give the store and is sent as a parameter; the database clock is never read. Keep leases much longer than the clock skew between hosts.
- The key's SHA-256 is the primary key, so keys of any length work; a hash collision is detected and throws `InvalidOperationException`.
- `CapacityExceeded` is never returned: the table has no entry limit. Expiry plus purge bound its size.
- `IsEphemeral` is `false`.

## Stored results

Results are stored as `{"ok":true,"value":...}` or `{"ok":false,"error":{...}}` in a `jsonb` column, serialized with `PostgresIdempotencyStoreOptions.SerializerOptions` (default: the Atya JSON conventions). Supply a source-generated `JsonSerializerContext` as the `TypeInfoResolver` for trimming or AOT.

The value type is stored as a namespace-qualified name with generic arguments and no assembly name, and is only compared, never resolved to a `Type`. Renaming a result type, or changing its JSON shape incompatibly, turns live replays into `PayloadMismatch` until their replay window ends; the operation is never silently re-executed.

## Cleanup

`PostgresIdempotencyStore.PurgeExpiredAsync(batchSize)` deletes entries that expired more than `PurgeGrace` ago (default 5 minutes, so a slow owner's late completion still lands). The store has no timer: call it from a periodic job (for example `Atya.Hosting.BackgroundServices`).

## Scope

Completion does not join your database transaction: the 2.0 store contract has no transaction parameter. A crash between your side effect and completion re-runs the operation on retry, which is the documented at-least-once behavior of the executor.

## Error Codes

The store defines no Result error codes. The codes callers see (`atya.application.idempotency.in_progress`, `payload_mismatch`, `key_required`, `expired`, `capacity_exceeded`) belong to `Atya.Application.Idempotency` and are listed in its README; `capacity_exceeded` is never produced by this store (the table has no entry limit).

Invalid arguments are rejected with standard .NET argument exceptions: an invalid `Schema` (not a lower-case PostgreSQL identifier) throws `ArgumentException` at registration or script generation, a negative `PurgeGrace` throws `ArgumentOutOfRangeException`, an unknown script `version` throws `ArgumentOutOfRangeException`, and a key-hash collision throws `InvalidOperationException`.

## Why these dependencies

`Atya.Application.Idempotency` (the contract), `Atya.Foundation.Results`, `Atya.Foundation.Guards`, `Atya.Foundation.Serialization` (default JSON conventions), and `Microsoft.Extensions.DependencyInjection.Abstractions` for the registration extension. There is no Npgsql or EF Core dependency: you bring your own `DbDataSource`.

## Links

- NuGet: https://www.nuget.org/packages/Atya.Application.Idempotency.PostgreSql
- Repository: https://github.com/AtyaLibraries/Atya/tree/main/packages/Application/Idempotency.PostgreSql
- License: https://github.com/AtyaLibraries/Atya/blob/main/packages/Application/Idempotency.PostgreSql/LICENSE

## License

MIT.
