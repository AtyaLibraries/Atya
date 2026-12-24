# Atya.Foundation.Results

Result and Error primitives for expected, recoverable outcomes in Atya libraries.

[![NuGet Version](https://img.shields.io/nuget/v/Atya.Foundation.Results?style=for-the-badge&logo=nuget&logoColor=white&label=NuGet&color=512BD4)](https://www.nuget.org/packages/Atya.Foundation.Results)
[![Downloads](https://img.shields.io/nuget/dt/Atya.Foundation.Results?style=for-the-badge&logo=nuget&logoColor=white&label=Downloads&color=512BD4)](https://www.nuget.org/packages/Atya.Foundation.Results)
![.NET 10.0](https://img.shields.io/badge/.NET_10.0-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)
[![License: MIT](https://img.shields.io/badge/License-MIT-512BD4?style=for-the-badge)](https://github.com/AtyaLibraries/Atya/blob/main/packages/Foundation/Results/LICENSE)
[![Build](https://img.shields.io/github/actions/workflow/status/AtyaLibraries/Atya/ci.yml?branch=main&style=for-the-badge&logo=githubactions&logoColor=white&label=Build)](https://github.com/AtyaLibraries/Atya/actions/workflows/ci.yml)

## Overview

`Atya.Foundation.Results` models expected failures as values. Use it for validation errors, not-found outcomes, conflicts, and upstream refusals where throwing exceptions would turn normal control flow into error handling.

The package is intentionally small and dependency-free: `Error`, `ErrorKind`, `Result`, and `Result<T>`, plus async combinators and the `Error` JSON converter.

## Installation

```bash
dotnet add package Atya.Foundation.Results
```

```powershell
Install-Package Atya.Foundation.Results
```

```xml
<PackageReference Include="Atya.Foundation.Results" Version="<latest-stable>" />
```

## Quick Start

```csharp
using Atya.Foundation.Results;

static Result<string> ValidateName(string? name)
{
    if (string.IsNullOrWhiteSpace(name))
    {
        return Result.Failure<string>(
            "atya.foundation.results.name-required",
            "A name is required.",
            ErrorKind.Validation);
    }

    return Result.Success(name);
}

var message = ValidateName("Atya").Match(
    value => $"Hello, {value}.",
    error => $"{error.Code}: {error.Message}");
```

The console sample under `samples/Results.Samples.Console` compiles this same pattern.

## Feature Tour

### Error

`Error` carries a stable code, a human-readable message, an `ErrorKind`, an optional `Target`, and child `Details`. `Details` is an immutable snapshot. `ErrorKind` includes the transient kinds `Unavailable` (7), `Timeout` (8) and `TooManyRequests` (9). `ToString()` on `Result` and `Result<T>` never throws and never prints the success value (`Success` or `Failure(code)`).

```csharp
var error = new Error(
    "atya.foundation.results.not-found",
    "The requested item was not found.",
    ErrorKind.NotFound);
```

Use `Target` for the field, property, or resource the error applies to. Use `Details` for structured child errors, such as one child per validation failure.

```csharp
var error = new Error(
    "atya.foundation.results.validation",
    "Validation failed.",
    target: null,
    details:
    [
        new Error(
            "atya.foundation.results.name-required",
            "A name is required.",
            target: "Name",
            kind: ErrorKind.Validation),
    ],
    kind: ErrorKind.Validation);
```

`Details` is never `null`; constructors copy the supplied child list. Error equality is structural: `Code`, `Message`, `Kind`, `Target`, and the ordered child `Details` all participate in equality and hash-code generation.

### Result

Use `Result` when an operation has no success value.

```csharp
Result outcome = Result.Success();
Result failed = Result.Failure("atya.foundation.results.conflict", "The item changed.", ErrorKind.Conflict);
```

### Result<T>

Use `Result<T>` when an operation returns a value on success.

```csharp
Result<int> parsed = Result.Success(42);
Result<string> text = parsed.Map(value => value.ToString(CultureInfo.InvariantCulture));
```

### Match, Map, and Bind

`Match` converts both states to a single value. `Map` transforms only the success value. `Bind` chains another result-returning operation and propagates failures.

```csharp
Result<int> loaded = Result.Success(42);

Result<string> formatted = loaded
    .Bind(value => value > 0
        ? Result.Success(value.ToString(CultureInfo.InvariantCulture))
        : Result.Failure<string>("atya.foundation.results.invalid", "Value must be positive.", ErrorKind.Validation));
```

### Async chains

`Task<Result<T>>`, `ValueTask<Result<T>>`, `Task<Result>` and `ValueTask<Result>` have the same `Map`, `Bind` and `Match`, so an async chain reads like the synchronous one. The delegate flavour is in the name and nothing is overloaded, so a lambda never has two candidate overloads: `Map`, `Bind` and `Match` take synchronous delegates; `MapAsync`, `BindAsync` and `MatchAsync` take asynchronous ones. `Result` and `Result<T>` have `MapAsync`, `BindAsync` and `MatchAsync` as instance methods (`Task` delegates).

```csharp
Result<string> text = await ParseAsync("21")      // Task<Result<int>>
    .BindAsync(n => DoubleAsync(n))               // no lambda type annotations needed
    .BindAsync(n => DoubleAsync(n))
    .MapAsync(async n => await FormatAsync(n))
    .Map(s => s.ToUpperInvariant());              // a synchronous step in the same chain
```

Every await uses `ConfigureAwait(false)`. The combinators take no `CancellationToken`: capture the token in the delegate. A failure short-circuits: the delegate is not invoked and the error flows through unchanged. A null delegate throws `ArgumentNullException` immediately; a binder that returns `null` instead of a result throws `InvalidOperationException` through the returned task.

### Serialization stance

`Error` is a wire value. `Result` and `Result<T>` are not.

- Serialize the success value, or an `Error`, and rebuild the result on the other side. `JsonSerializer` on a `Result` or `Result<T>` (and a read into one) now fails with a `NotSupportedException` that says so, instead of failing inside a throwing getter. A converter you register on `JsonSerializerOptions` still takes precedence.
- `ErrorJsonConverter` (`Atya.Foundation.Results.Serialization`) is the normative converter for `Error`. It is opt-in: `options.Converters.Add(new ErrorJsonConverter())`. Without it, `Error` serializes exactly as before.

The wire contract of `ErrorJsonConverter`:

| Aspect | Contract |
|---|---|
| Shape | `{ "code", "message", "kind", "target", "details" }`; names are fixed lower camel case and ignore `PropertyNamingPolicy` |
| `kind` | the `ErrorKind` member name as declared (for example `"NotFound"`) |
| `target` | written verbatim (never renamed), omitted when null |
| `details` | recursive, same shape, omitted when empty; depth is bounded by `JsonSerializerOptions.MaxDepth` on read and write |
| Reading | tolerant: names match case-insensitively, unknown properties are skipped, a missing or null `target` is null, a missing or null `details` is empty, `kind` accepts a name (any case) or a defined number, and an unknown or undefined `kind` reads as `Failure` |
| Strict | a missing, blank or non-string `code` or `message`, or a payload that is not an object, is a `JsonException` |

## Error Codes

Error codes should be stable, lowercase, and owned by the package or application concept that emits them. Atya packages use the shape `atya.{area}.{name}.{error}`.

This package documents these sample codes in tests and samples:

| Code | Meaning |
|---|---|
| `atya.foundation.results.name-required` | Sample validation failure. |
| `atya.foundation.results.failure` | Generic test failure. |

Consumers should define their own domain-specific codes rather than reusing sample codes.

## Dependencies

This package has no runtime dependencies.

## Compatibility

Targets `net10.0`.

## Testing

```bash
dotnet test
```

## Benchmarks

Benchmarks live in `benchmarks/Results.Benchmarks`.

```bash
dotnet run --project benchmarks/Results.Benchmarks/Results.Benchmarks.csproj -c Release -- --list flat
```

## Links

- Repository: https://github.com/AtyaLibraries/Atya/tree/main/packages/Foundation/Results
- NuGet: https://www.nuget.org/packages/Atya.Foundation.Results
- Samples: https://github.com/AtyaLibraries/Atya/tree/main/packages/Foundation/Results/samples
- License: https://github.com/AtyaLibraries/Atya/blob/main/packages/Foundation/Results/LICENSE
