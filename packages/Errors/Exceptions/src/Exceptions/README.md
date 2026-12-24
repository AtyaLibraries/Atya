# Atya.Errors.Exceptions

Reusable exception taxonomy for modern .NET applications.
## Installation

```bash
dotnet add package Atya.Errors.Exceptions
```

```xml
<PackageReference Include="Atya.Errors.Exceptions" Version="<latest-stable>" />
```

## Quick Start

Throw the taxonomy exception that names the failure, give it a stable error code, and project its metadata before it reaches a log or a response:

<!-- compile -->
```csharp
using Atya.Errors.Exceptions;

try
{
    throw new NotFoundException(
        "Order 42 was not found.",
        "atya.orders.order.not_found",
        new Dictionary<string, object?> { ["orderId"] = 42, ["connection"] = "Server=prod-db;Password=secret" });
}
catch (AtyaException exception)
{
    IReadOnlyDictionary<string, object?> safe = exception.GetBoundedMetadata(
        new ExceptionMetadataPolicy { AllowedKeys = new HashSet<string> { "orderId" } });

    Console.WriteLine($"{exception.ErrorCode}: {safe.Count} entry ({string.Join(", ", safe.Keys)})");
}
```


## Included APIs

- `AtyaException`
- `BusinessRuleViolationException`
- `ConcurrencyException`
- `ConflictException`
- `ForbiddenException`
- `InfrastructureException`
- `NotFoundException`
- `UnauthorizedException`
- `ValidationException`
- `ValidationExceptionItem`
- `ExceptionErrorCodes`
- `ExceptionMetadataPolicy`

## Error Codes

Every taxonomy exception has a stable default `ErrorCode`, exposed as a constant so the table is part of the public API. An explicit `errorCode` argument always overrides the default, and a blank one reads as `null`. A default value never changes within a major version: consumers match on it (it is the `errorCode` member of the ProblemDetails response).

| Exception | Default code | Constant |
|---|---|---|
| `BusinessRuleViolationException` | `business.rule_violation` | `ExceptionErrorCodes.BusinessRuleViolation` |
| `ConcurrencyException` | `resource.concurrency_conflict` | `ExceptionErrorCodes.ConcurrencyConflict` |
| `ConflictException` | `resource.conflict` | `ExceptionErrorCodes.Conflict` |
| `ForbiddenException` | `auth.forbidden` | `ExceptionErrorCodes.Forbidden` |
| `InfrastructureException` | `infrastructure.failure` | `ExceptionErrorCodes.InfrastructureFailure` |
| `NotFoundException` | `resource.not_found` | `ExceptionErrorCodes.NotFound` |
| `UnauthorizedException` | `auth.unauthorized` | `ExceptionErrorCodes.Unauthorized` |
| `ValidationException` | `validation.failed` | `ExceptionErrorCodes.ValidationFailed` |

Codes you define yourself should follow the fleet convention `atya.{area}.{name}.{error}` (for example `atya.orders.order.not_found`). The defaults above predate that convention and keep their values until the next major version.

## Validated validation items

`ValidationExceptionItem.Create(propertyName, message, errorCode, attemptedValue)` rejects a null or blank property name or message, and a blank (non-null) error code, and trims the code. Prefer it to the constructor, which stays for compatibility and accepts blank fields. `AttemptedValue` is diagnostic data and can hold sensitive input: ProblemDetails omits it by default.

```csharp
throw new ValidationException(
    "Order is invalid.",
    [
        ValidationExceptionItem.Create("quantity", "Quantity must be positive.", "atya.orders.order.quantity_not_positive"),
    ]);
```

## Metadata is bounded diagnostic data

`AtyaException.Metadata` is a snapshot taken at construction (later changes to the dictionary you passed are not visible, and the snapshot is read-only), but the values in it are whatever the throwing code supplied. Before metadata reaches a serializer (a response body, a log sink, a message), project it with `GetBoundedMetadata()`; do not serialize `Metadata` directly.

```csharp
IReadOnlyDictionary<string, object?> safe = exception.GetBoundedMetadata(new ExceptionMetadataPolicy
{
    AllowedKeys = new HashSet<string> { "entityId", "entityName" },
});
```

The default policy keeps at most 16 entries (in ordinal key order) with keys up to 64 characters, truncates strings at 256 characters, keeps scalars, projects dictionaries and sequences up to depth 3 and 16 items each, and replaces every other object with its type name. It never calls `ToString()` or reads members of an arbitrary object, so a secret held in a rich object does not leak. `AllowedKeys` (ordinal) restricts which top-level keys pass.


## Why These Dependencies

- `Atya.Foundation.Guards` validates constructor and factory arguments (for example the blank-message checks).

The package has no other dependency: it does not reference ASP.NET Core, a serializer or a logging abstraction, so it can sit in a domain or application layer. Mapping these exceptions to HTTP is the job of `Atya.Errors.ProblemDetails`.

## Links

- [NuGet package](https://www.nuget.org/packages/Atya.Errors.Exceptions)
- [Source repository](https://github.com/AtyaLibraries/Atya/tree/main/packages/Errors/Exceptions)
- [Atya Libraries](https://github.com/AtyaLibraries)
