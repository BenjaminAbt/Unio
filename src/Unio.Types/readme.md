# Unio.Types

![Unio logo](https://raw.githubusercontent.com/BenjaminAbt/Unio/main/res/unio.png)

Pre-built, high-performance sentinel and value types for use with [Unio](https://github.com/BenjaminAbt/Unio) discriminated unions.

## Usage

Targets .NET 8, .NET 9, .NET 10 and .NET 11. Compatible with Native AOT and trimming; reference AOT metadata is verified on .NET 10 and newer. Serialization of wrapped application values still requires metadata for those types.

```csharp
using Unio;
using Unio.Types;

Unio<int, NotFound> lookup = new NotFound();
bool missing = lookup.IsT1;
```

## Included Types

### Markers (empty sentinel structs)
`Yes`, `No`, `Maybe`, `True`, `False`, `Unknown`, `All`, `Some`, `None`, `Empty`, `Pending`, `Cancelled`, `Timeout`, `Skipped`, `Invalid`, `NotFound`, `Forbidden`, `Unauthorized`, `Conflict`, `BadRequest`, `Accepted`, `NoContent`, `Created`, `Updated`, `Deleted`, `Unchanged`, `Success`, `Error`, `Disabled`, `Expired`, `RateLimited`

### Value carriers
`Success<T>`, `Error<T>`, `Result<T>`, `NotFound<T>`, `Created<T>`, `Updated<T>`, `ValidationError<T>` expose `Value`. `ValidationError` exposes a string `Message`.

All types are `readonly struct` with `IEquatable<T>`, `==`/`!=` operators and `AggressiveInlining` on hot paths.

## Return an ID or a validation message

Reference both `Unio` and `Unio.Types`. The generic `Created<T>` carries a value. The non-generic `Created` marker carries only the outcome.

```csharp
using Unio;
using Unio.Types;

Unio<Created<int>, ValidationError> saved = new Created<int>(42);
string message = saved.Match(
    static created => $"Saved item {created.Value}",
    static error => error.Message);
```
