# Atya.Foundation.Primitives

Low-level reusable primitives for Atya foundation packages.

## Quick Start

<!-- compile -->
```csharp
using Atya.Foundation.Primitives.Errors;
using Atya.Foundation.Primitives.Paging;
using Atya.Foundation.Primitives.Results;
using Atya.Foundation.Primitives.StronglyTypedIds;
using Atya.Foundation.Primitives.ValueObjects;

OrderId orderId = new(Guid.NewGuid());
Money total = new(149.90m, "USD");

Result<OrderSummary> success = Result.Success(new OrderSummary(orderId, total));
Result<OrderSummary> failure = Result.Failure<OrderSummary>(Error.Create("customer.email.invalid", "Customer email is invalid."));

PagedRequest request = new(pageNumber: 2, pageSize: 25);
PagedResult<OrderSummary> page = new([success.Value!], request.PageNumber, request.PageSize, totalCount: 51);

Console.WriteLine($"{orderId} costs {total}");
Console.WriteLine($"Failure code: {failure.Error.Code}");
Console.WriteLine($"Skip {request.Skip}, has next page: {page.HasNextPage}");

file sealed record OrderSummary(OrderId OrderId, Money Total);

file sealed record OrderId(Guid Value) : StronglyTypedId<Guid>(Value);

file sealed class Money(decimal amount, string currency) : ValueObject
{
    public decimal Amount { get; } = amount;

    public string Currency { get; } = currency;

    public override string ToString() => $"{Amount} {Currency}";

    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Amount;
        yield return Currency;
    }
}
```

## Included primitives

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

## Installation

```bash
dotnet add package Atya.Foundation.Primitives
```

## Error Codes

Primitives defines no error codes of its own: an `Error` carries the code you give it, and the package never invents one. Invalid construction is a programmer error and throws a standard exception (`ArgumentException` for an empty code or message, `ArgumentOutOfRangeException` for a page number or size below one, and so on); see the invariants above.

## Why These Dependencies

- `Atya.Foundation.Abstractions` supplies the contracts these types implement (`IResult`, `IPagedQuery` and friends).
- `Atya.Foundation.Guards` validates constructor and factory arguments.

## Links

- NuGet: https://www.nuget.org/packages/Atya.Foundation.Primitives
- Repository: https://github.com/AtyaLibraries/Atya/tree/main/packages/Foundation/Primitives
- Samples: https://github.com/AtyaLibraries/Atya/tree/main/packages/Foundation/Primitives/samples
- License: https://github.com/AtyaLibraries/Atya/blob/main/packages/Foundation/Primitives/LICENSE
