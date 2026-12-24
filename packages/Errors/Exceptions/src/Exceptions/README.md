# Atya.Errors.Exceptions

Reusable exception taxonomy for modern .NET applications.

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

## Default error codes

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

## Install

```bash
dotnet add package Atya.Errors.Exceptions
```
