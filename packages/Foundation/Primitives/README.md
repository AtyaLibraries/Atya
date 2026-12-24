# Primitives

Low-level reusable primitives for Atya foundation packages.

| | |
| --- | --- |
| Repository | [https://github.com/AtyaLibraries/Atya](https://github.com/AtyaLibraries/Atya/tree/main/packages/Foundation/Primitives) |
| NuGet | `Atya.Foundation.Primitives` |
| License | MIT |

> This README is the repository landing page. A minimal, consumer-facing copy
> is packed into the NuGet package from `src/Primitives/README.md`.

## Purpose

`Atya.Foundation.Primitives` provides low-level reusable primitives that build on
`Atya.Foundation.Abstractions` without pulling in framework-specific behavior.

## Included Types

- `Error`
- `Result`
- `Result<TValue>`
- `ValueObject`
- `StronglyTypedId<TValue>`
- `PagedRequest`
- `PagedResult<T>`

## Invariants and serialization (1.x hardening)

- **Validated state.** `Error`, `PagedRequest`, `PagedResult<T>` and `StronglyTypedId<TValue>` establish their state in validated constructors and factories. Their public `init` accessors are kept for compatibility but now validate too, so `error with { Code = "" }` or `request with { PageNumber = 0 }` throws instead of bypassing the constructor guards. They are `[Obsolete]` and are removed in 2.0: build a new instance through the constructor or factory.
- **Snapshots.** `PagedResult<T>` copies the items it is given (a later change to your list is not visible) and compares by sequence, so equality and `GetHashCode()` are stable and a `with` expression is safe.
- **Identifier JSON.** Without a converter an identifier serializes as `{"Value":...}`, which is unchanged. Opt in to a scalar form (`"3f2504e0-..."`, `42`) with `StronglyTypedIdJsonConverterFactory` (reflection based, not trim/AOT safe) or, for any shape including a struct, with the explicit `StronglyTypedIdJsonConverter<TId, TValue>`:

```csharp
var options = new JsonSerializerOptions { Converters = { new StronglyTypedIdJsonConverterFactory() } };

// Explicit and AOT friendly, also for a readonly record struct:
options.Converters.Add(new StronglyTypedIdJsonConverter<ProductId, int>(id => id.Value, value => new ProductId(value)));
```

- **Recipe: the struct shape.** A `readonly record struct` identifier avoids the allocation per id. It implements `IParsable<T>` for route, query and minimal API binding, and EF Core takes the same two lambdas as a value converter (`new ValueConverter<ProductId, int>(id => id.Value, value => new ProductId(value))`). The recipe is compile-tested in `StronglyTypedIdJsonTests`.

```csharp
public readonly record struct ProductId(int Value) : IParsable<ProductId>
{
    public static ProductId Parse(string s, IFormatProvider? provider) => new(int.Parse(s, provider));

    public static bool TryParse(string? s, IFormatProvider? provider, out ProductId result)
    {
        if (int.TryParse(s, NumberStyles.Integer, provider, out var value))
        {
            result = new ProductId(value);
            return true;
        }

        result = default;
        return false;
    }
}
```

## Layout

- `src/Primitives/` for the shipped package
- `tests/Primitives.UnitTests/` for behavioral coverage
- `samples/Primitives.Samples.Console/` for runnable usage examples
- `benchmarks/Primitives.Benchmarks/` for BenchmarkDotNet coverage

## Build, Test, Pack

```bash
dotnet restore ./Primitives.sln
dotnet build ./Primitives.sln --configuration Release --no-restore
dotnet test ./tests/Primitives.UnitTests/Primitives.UnitTests.csproj --configuration Release --no-build
dotnet pack ./src/Primitives/Primitives.csproj --configuration Release --no-build
```

Artifacts land in `artifacts/packages/`.
