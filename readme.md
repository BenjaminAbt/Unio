<div align="center">
<img src="res/unio.png" alt="Unio logo" width="160" />
</div>

# Unio

Discriminated unions with 2–20 cases for .NET. Model alternatives explicitly, handle every case, and avoid boxing when constructing or matching values through their declared case types.

[![Build](https://img.shields.io/github/actions/workflow/status/BenjaminAbt/Unio/main-build.yml?branch=main)](https://github.com/BenjaminAbt/Unio/actions/workflows/main-build.yml)
[![NuGet](https://img.shields.io/nuget/v/Unio)](https://www.nuget.org/packages/Unio)
[![License: MITNC-1.0](https://img.shields.io/badge/License-MITNC--1.0-red.svg)](LICENSE)

[Get started](#install) · [Usage](#usage) · [API reference](#api-reference) · [Examples](#real-world-examples) · [Benchmarks](#benchmarks) · [Contributing](CONTRIBUTING.md)

## Why Unio?

- **Explicit alternatives:** represent success, errors, states, and other outcomes with 2–20 case types.
- **Exhaustive handling:** `Match` and `Switch` require a handler for every case.
- **Typed storage:** generic unions are `readonly struct` values with a typed field for each case. Named unions can be generated classes or readonly structs.
- **Native patterns:** on .NET 11 with C# 15, use `switch` expressions and `is` patterns on stored values.
- **Practical integrations:** optional packages provide named unions, result types, functional extensions, and ASP.NET Core Minimal API results.

## Contents

- **Getting started:** [Install](#install) · [Generic unions](#generic-unions) · [Named unions](#named-unions)
- **Integrations:** [Pre-built types](#pre-built-types-uniotypes) · [ASP.NET Core](#aspnet-core-minimal-apis-unioaspnetcore) · [Functional extensions](#functional-extensions-unioextensions)
- **Language and serialization:** [Pattern matching](#pattern-matching) · [.NET 11 behavior changes](#behavior-changes-on-net-11) · [System.Text.Json](#systemtextjson-net-11)
- **Reference:** [Union API](#api-reference) · [Unio.Types](#uniotypes) · [Source generator and diagnostics](#source-generator)
- **More:** [Real-world examples](#real-world-examples) · [Native AOT and trimming](#native-aot-and-trimming) · [Benchmarks](#benchmarks) · [Build and test](#build-and-test) · [Release](#release) · [License](#license)

## Install

Start with `dotnet add package Unio`. Each package name below links to its usage guide. This table describes `main`. Features added since the [latest release](https://github.com/BenjaminAbt/Unio/releases/latest) may require a local build.

| Package | Purpose | Command |
| --- | --- | --- |
| [Unio](src/Unio/readme.md) | Generic unions, `UnioBase<...>`, and `[GenerateUnio]` | `dotnet add package Unio` |
| [Unio.Types](src/Unio.Types/readme.md) | Result and marker types such as `Success<T>`, `None`, and `NotFound` | `dotnet add package Unio.Types` |
| [Unio.Extensions](src/Unio.Extensions/readme.md) | Cancellable pipelines, async streams and typed operators for 2–20 cases | `dotnet add package Unio.Extensions` |
| [Unio.Extensions.Validations](src/Unio.Extensions.Validations/readme.md) | Collect independent validation errors | `dotnet add package Unio.Extensions.Validations` |
| [Unio.Serialization.SystemTextJson](src/Unio.Serialization.SystemTextJson/readme.md) | Explicit case names and AOT-compatible JSON contracts | `dotnet add package Unio.Serialization.SystemTextJson` |
| [Unio.Serialization.MemoryPack](src/Unio.Serialization.MemoryPack/readme.md) | Serialize tagged binary values with checked slot indices | `dotnet add package Unio.Serialization.MemoryPack` |
| [Unio.Persistence.EntityFrameworkCore](src/Unio.Persistence.EntityFrameworkCore/readme.md) | Persist JSON contracts with change tracking | `dotnet add package Unio.Persistence.EntityFrameworkCore` |
| [Unio.AspNetCore](src/Unio.AspNetCore/readme.md) | Shared HTTP policies for Minimal APIs, MVC, filters and exception handling | `dotnet add package Unio.AspNetCore` |
| [Unio.Web.OpenApi](src/Unio.Web.OpenApi/readme.md) | Describe JSON unions and HTTP response schemas | `dotnet add package Unio.Web.OpenApi` |
| [Unio.Telemetry.Metrics](src/Unio.Telemetry.Metrics/readme.md) | Count outcomes and measure durations with System.Diagnostics.Metrics | `dotnet add package Unio.Telemetry.Metrics` |
| [Unio.Telemetry.OpenTelemetry](src/Unio.Telemetry.OpenTelemetry/readme.md) | Trace pipeline outcomes and count calls | `dotnet add package Unio.Telemetry.OpenTelemetry` |
| [Unio.Testing](src/Unio.Testing/readme.md) | Assert typed slots and payloads | `dotnet add package Unio.Testing` |
| [Unio.SourceGenerator](src/Unio.SourceGenerator/readme.md) | Generates named classes and readonly structs | `dotnet add package Unio.SourceGenerator` |
| [Unio.Analyzers](src/Unio.Analyzers/readme.md) | Fourteen optional Roslyn diagnostics and five IDE fixes | `dotnet add package Unio.Analyzers` |

Runtime packages target .NET 8, 9, 10, and 11. .NET 8 and 9 are compatibility targets for existing apps. The source generator runs at build time and requires Roslyn 5.0 or later (.NET 10 SDK or later), including when the app targets .NET 8 or 9. Native C# union patterns require both .NET 11 and C# 15.

### Upgrading to Unio 4

Update all Unio packages to the same 4.x version. Replace the following package IDs in your project and any central version declarations together. Keep the existing C# imports. Each replacement ships the same assembly name as its predecessor, so remove the old reference when adding the new one.

| Previous package ID | New package ID |
| --- | --- |
| `Unio.SystemTextJson` | `Unio.Serialization.SystemTextJson` |
| `Unio.MemoryPack` | `Unio.Serialization.MemoryPack` |
| `Unio.EntityFrameworkCore` | `Unio.Persistence.EntityFrameworkCore` |
| `Unio.OpenApi` | `Unio.Web.OpenApi` |
| `Unio.OpenTelemetry` | `Unio.Telemetry.OpenTelemetry` |

For validation, install `Unio.Extensions.Validations` and use `using Unio.Validation;`. The NuGet package named `Unio.Validation` belongs to a different project.

## Usage

| When you need to… | Start with |
| --- | --- |
| Distinguish two slots of the same type, including nulls | [Explicit slot selection](src/Unio/readme.md#explicit-slot-selection) |
| Stop at the first error or collect every failure | [Sequence and Traverse](src/Unio.Extensions/readme.md#fallible-steps-and-collections) or [ValidateAll and Collect](src/Unio.Extensions.Validations/readme.md) |
| Preserve the selected case across storage and HTTP | [JSON discriminators](src/Unio.Serialization.SystemTextJson/readme.md), [EF Core conversion](src/Unio.Persistence.EntityFrameworkCore/readme.md) and [OpenAPI schemas](src/Unio.Web.OpenApi/readme.md) |
| Map the same errors in controllers and endpoints | [Shared HTTP policy](src/Unio.AspNetCore/readme.md#shared-http-policy) |
| Track outcomes without exposing payloads | [.NET counters and durations](src/Unio.Telemetry.Metrics/readme.md) or [OpenTelemetry spans and counts](src/Unio.Telemetry.OpenTelemetry/readme.md) |

### Generic unions

Install `Unio`, then create a union from any of its case types:

```csharp
using Unio;

Unio<int, string> result = 42;

string message = result.Match(
    static number => $"Number: {number}",
    static text => text);

if (result.TryGetT0(out int number))
    Console.WriteLine(number);

result.Switch(
    static n => Console.WriteLine(n),
    static error => Console.Error.WriteLine(error));
```

Cases are indexed from zero. Use `FromT0` through `FromT19` for explicit slot selection up to the union's arity. For example, `Unio<string, string>.FromT1("second")` selects the second slot even when both cases have the same type. Use a typed constructor to select a case explicitly, for example `new Unio<object, string>((object)"text")` selects case 0. Typed constructors are available on every target framework and also support interface cases. A default-initialized union selects case 0 and stores its default value.

### Named unions

Install both `Unio` and `Unio.SourceGenerator`, then declare a top-level, non-generic partial class with 2–20 distinct case types.

```csharp
using Unio;

[GenerateUnio]
public partial class StringOrInt : UnioBase<string, int>;
```

The generated sealed class inherits the union API and adds typed constructors, conversions where C# permits them, and equality. Use a typed constructor for an interface, `dynamic`, or a base type such as `object`. With C# 15 on .NET 11, interface and base-type cases also support language-level union conversions. The type arguments to `UnioBase<...>` define the cases independently of additional constructors. [Generator requirements and diagnostics](src/Unio.SourceGenerator/readme.md)

```csharp
StringOrInt input = "hello";

string message = input.Match(
    static text => $"Text: {text}",
    static number => $"Number: {number}");

StringOrInt one = 42;
StringOrInt another = new(42);
bool equal = one == another; // true
```

For a named value type, list the ordered case types in the attribute. The generated struct forwards the typed operations and exposes `AsUnion()` for extensions. It has the same storage costs and default slot as the underlying generic union.

```csharp
[GenerateUnio(typeof(string), typeof(int))]
public readonly partial struct TextOrCount;
```

### Pre-built Types (`Unio.Types`)

Use marker structs for cases without data and wrappers for cases with data. [Included types](#uniotypes)

```csharp
using Unio;
using Unio.Types;

// API result pattern with pre-built markers
Unio<User, NotFound, Forbidden> GetUser(int id)
{
    if (!IsAuthorized()) return new Forbidden();
    User? user = _repo.Find(id);
    return user is not null ? user : new NotFound();
}

// Rich results with value-carrying types
Unio<Success<Order>, ValidationError, Conflict> CreateOrder(OrderRequest req)
{
    if (!Validate(req, out string errors)) return new ValidationError(errors);
    if (HasConflict(req)) return new Conflict();
    return new Success<Order>(ProcessOrder(req));
}
```

### ASP.NET Core Minimal APIs (`Unio.AspNetCore`)

Map generic unions and named classes with 2–20 cases to `IResult` with `ToHttpResult()`. Use `ToMappedHttpResult()` to opt into payload unwrapping, validation errors, rate limits and ProblemDetails. Use `ProducesUnio<...>()` to describe the possible responses. [ASP.NET Core configuration](src/Unio.AspNetCore/readme.md)

```csharp
using Unio;
using Unio.AspNetCore.MinimalApi;
using Unio.Types;

app.MapGet("/users/{id:int}", (int id, IUserService svc) =>
{
    Unio<User, NotFound, Forbidden> result = svc.GetUser(id);
    return result.ToHttpResult(); // User -> 200 OK, NotFound -> 404, Forbidden -> 403
});
```

### Functional Extensions (`Unio.Extensions`)

Use `Unio.Extensions` for transformations, validation, recovery, and task pipelines. [Extension methods](src/Unio.Extensions/readme.md)

```csharp
using Unio;
using Unio.Extensions;

Unio<int, string> value = "invalid";

int normalized = value
    .TapT1(static error => Console.WriteLine(error))
    .EnsureT1(static e => e.Length < 20, static _ => -1)
    .RecoverT1(static _ => -1);

Unio<double, string> asyncMapped = await ((Unio<int, string>)21)
    .BindT0Async(static i => Task.FromResult(i * 2.0));
```

Use `FlatMapT0` for operations that can themselves return errors. `FlatMapTn`, `MapAll` and `MatchOr` support unions with 2–20 cases. For cancellable two-case pipelines use `FlatMapT0Async` and `TapT0Async` with callbacks that accept the payload and a cancellation token. `Sequence` and `Traverse` stop at the first error. `Partition` retains both lists. The `ValueAsync` extensions support synchronously completed callbacks without a per-call task allocation. [Composition examples](src/Unio.Extensions/readme.md)

## Pattern matching

`Match` and `Switch` invoke one handler based on the active slot and require a handler for every slot. On .NET 11 with C# 15, type patterns instead match the runtime type of the stored value. This applies to generic unions and to named unions generated with C# 15. [C# union types](https://learn.microsoft.com/dotnet/csharp/language-reference/builtin-types/union)

```csharp
Unio<int, string?> result = 42;

string text = result switch
{
    int n and > 0 => $"Positive: {n}",
    int n => $"Number: {n}",
    string s => s,
    null => "No value",
};

bool isPositive = result is int value && value > 0;
```

The compiler warns about missing cases in a `switch` expression (for example, CS8509). Include a `null` arm when a case can hold `null`, including when the default value of case 0 is `null`. A `switch` expression with no matching arm throws `SwitchExpressionException`.

The same syntax works with the named union from the previous example.

```csharp
StringOrInt result = "hello";
int lengthOrValue = result switch
{
    string text => text.Length,
    int number => number,
};
```

### Behavior changes on .NET 11

Unio 3.0 marks generic unions and C# 15-generated named unions as C# union types on .NET 11. These changes apply when upgrading the .NET 11 package from 2.x.

| Operation | Behavior on .NET 11 |
| --- | --- |
| `union is T` | Tests the stored value. For example, `union is IFormattable` tests whether the stored value implements that interface. Cast to `object` first to test the wrapper. An incompatible type pattern reports CS8121. |
| Overlapping case types | The first matching `switch` arm wins. A string stored in the `object` slot of `Unio<object, string>` matches `string`, while `Match` uses the handler for the `object` slot. |
| `union is null` | Matches a stored `null` and, for named unions, a null reference. Use `union == null` or `(object?)union is null` to test only a named union's reference. |
| `union is { Index: 0 }`, `var`, `==` | These operate on the wrapper. `Match`, `Switch`, and `TryGetTn` still use the active slot, including a slot that stores `null`. |
| `Value` | Nullable analysis can treat `Value` as maybe-null for a nullable case or an unconstrained type parameter. |
| `LangVersion` below 15 | Type patterns on generic unions can report CS9327. The source generator leaves named unions unmarked. |

### System.Text.Json (.NET 11)

For stable case names across .NET 8–11, use the optional [Unio.Serialization.SystemTextJson package](src/Unio.Serialization.SystemTextJson/readme.md). It supports generic and generated named unions with 2–20 cases. A discriminator such as `{"type":"large","value":7}` distinguishes two numeric cases even when both accept the same JSON number.

The built-in union contract writes the stored value without a wrapper or discriminator. Reading selects a case by JSON token kind. A token kind with no matching case or multiple matching cases throws `JsonException`. Examples include a boolean for `Unio<int, string>` and a number for `Unio<int, long>`. For ambiguous payloads, configure a type classifier or a custom converter. [System.Text.Json union contracts](https://learn.microsoft.com/dotnet/standard/serialization/system-text-json/union-types)

```csharp
using System.Text.Json;
using Unio;

string json = JsonSerializer.Serialize((Unio<int, string>)42); // 42
Unio<int, string> text = JsonSerializer.Deserialize<Unio<int, string>>("\"hello\"");
```

JSON `null` selects the first case that accepts null, or yields the default union if no case accepts it. A default generic union serializes the default value of case 0, for example `0` for `Unio<int, string>` and `null` for `Unio<string, int>`.

| Scenario | JSON contract |
| --- | --- |
| `Unio<...>` on .NET 11 | Reflection or a source-generated `JsonSerializerContext` |
| A named union generated with C# 15 | Reflection or a source-generated context that references the compiled named union. A JSON context in the same compilation cannot see union members added by the Unio generator. Use `Unio<...>` or a custom converter when both generators run in the same compilation. |
| .NET 8–10 or named unions generated without C# 15 | Supply a custom converter or serialize the selected case value. |

## API reference

In these member names, `n` is the case index.

| Member | Behavior |
| --- | --- |
| `Index`, `IsTn` | Identify the active slot. |
| `AsTn`, `TryGetTn(out value)` | Read a slot. `AsTn` throws `InvalidOperationException` for an inactive slot. |
| `TryPickTn(out value, out remainder)` | Extract a slot or return the remaining value or union. |
| `Match`, `Switch` | Dispatch by slot. Both have state and task-returning overloads. |
| `MapTn`, `ValueOrTn` | Map one slot to a new type or retrieve its value with a fallback. |
| `Value` | Read the stored value as `object`. Access boxes value types. |
| `HasValue`, `TryGetValue(out Tn)` | On .NET 11, check for a non-null value or retrieve it by runtime type. On failure, `TryGetValue` writes the default value. |
| `Equals`, `==`, `!=`, `GetHashCode` | Compare the active slot and its value. |
| `ToString`, `TryFormat` | Format the stored value, including UTF-16 and UTF-8 span overloads. |

### Case access and equality

`TryPickTn` returns the remaining union after a miss. With two cases, the remainder is the other case's type.

```csharp
Unio<int, string> result = "missing";

if (result.TryPickT0(out int number, out string error))
    Console.WriteLine(number);
else
    Console.Error.WriteLine(error);

int valueOrDefault = result.ValueOrT0(-1);
Unio<long, string> widened = result.MapT0(static n => (long)n);
```

Equality compares both the slot and the stored value. For example, two unions with the number `42` in different slots of `Unio<int, object>` compare unequal.

### Matching with local state

Generic unions store case values in typed fields. Matching a value directly as its declared case type uses typed access without boxing. Matching through a reference type can require boxing. Named union instances allocate as classes. Pass state to static callbacks to avoid per-call closures.

```csharp
int offset = 10;
Unio<int, string> result = 42;

int lengthOrValue = result.Match(
    offset,
    static (state, number) => state + number,
    static (state, text) => state + text.Length);
```

### Async matching

`Match` can return `Task<TResult>`, and `Switch` can return `Task`. Each runs only the active slot's handler. A tuple passes multiple state values to static handlers.

```csharp
Unio<int, string> result = 42;

int lengthOrValue = await result.Match(
    (Offset: 10, MinimumLength: 3),
    static (state, number) => Task.FromResult(number + state.Offset),
    static (state, text) => Task.FromResult(Math.Max(text.Length, state.MinimumLength)));

await result.Switch(
    static number => Console.Out.WriteLineAsync($"Number: {number}"),
    static text => Console.Out.WriteLineAsync(text));
```

## Unio.Types

`Unio.Types` provides 39 pre-built `readonly struct` types with `IEquatable<T>`, `==`/`!=` operators, and `[AggressiveInlining]` equality members.

### Marker types

| Category | Types | Notes |
| --- | --- | --- |
| **Boolean / Ternary** | `Yes`, `No`, `Maybe`, `True`, `False`, `Unknown` | Markers without payload fields |
| **Collection** | `All`, `Some`, `None`, `Empty` | Option / match-quantity sentinels |
| **State** | `Pending`, `Cancelled`, `Timeout`, `Skipped`, `Invalid`, `Disabled`, `Expired`, `RateLimited` | Workflow and lifecycle states |
| **HTTP / API** | `BadRequest` (400), `Unauthorized` (401), `Forbidden` (403), `NotFound` (404), `Conflict` (409), `Accepted` (202), `NoContent` (204) | Automatically mapped by `Unio.AspNetCore` |
| **CRUD** | `Created` (201), `Updated`, `Deleted`, `Unchanged` | Persistence outcome markers |
| **Result** | `Success`, `Error` | Binary outcome markers |

### Value-Carrying Types

All value-carrying wrappers support implicit conversion from `T`, `IEquatable<T>`, `==`/`!=`, and descriptive `ToString()` formatting:

| Type | Property | Description | Example |
| --- | --- | --- | --- |
| `Success<T>` | `T Value` | Success with result value | `new Success<Order>(order)` |
| `Error<T>` | `T Value` | Error with typed details | `new Error<string>("msg")` |
| `Result<T>` | `T Value` | Generic result wrapper | `new Result<int>(42)` |
| `NotFound<T>` | `T Value` | Not found with identifier | `new NotFound<int>(userId)` |
| `Created<T>` | `T Value` | Created with entity or ID (HTTP 201) | `new Created<int>(newId)` |
| `Updated<T>` | `T Value` | Updated with entity | `new Updated<User>(user)` |
| `ValidationError` | `string Message` | Validation error message | `new ValidationError("Name required")` |
| `ValidationError<T>` | `T Value` | Typed validation error details | `new ValidationError<string[]>(errors)` |

## Source generator

For named unions the generator derives case names from payload types. Specify `CaseNames = new[] { "Text", "Count" }` on the attribute to generate members such as `FromText`, `IsText`, `AsText` and `TryGetText`. Inferred names that collide with generated members are omitted. Use `DebuggerDisplay = true` to show the active index in a debugger.

The generator supplies typed constructors, valid implicit operators, and structural equality. The base class supplies matching, accessors, formatting, and slot transformations. With C# 15 on .NET 11, the generated `IUnionMembers` provider defines native union cases. A custom constructor may initialize an existing case.

The constructor takes a value of the declared case type. Use it for interfaces, `dynamic`, and base types for which C# disallows user-defined conversions. See [generator requirements](src/Unio.SourceGenerator/readme.md).

### Diagnostics

| Code | Severity | Description |
| --- | --- | --- |
| `UNIO001` | Error | Class marked with `[GenerateUnio]` does not inherit from `UnioBase<...>` |
| `UNIO002` | Error | `UnioBase<...>` has unsupported arity (must be 2–20) |
| `UNIO003` | Error | Duplicate type arguments in `UnioBase<...>` |
| `UNIO005` | Error | Nested, generic, abstract, static, or file-local union declaration |
| `UNIO006` | Error | Union declaration is missing `partial` |
| `UNIO007` | Error | JSON case names are incomplete, empty, duplicated or assigned to an unknown type |
| `UNIO008` | Error | Explicit case types require a readonly struct with closed, storable, non-recursive types |
| `UNIO009` | Error | Explicit case names are incomplete, invalid, duplicated or conflict with an existing or generated member |

`UNIO004` is reserved.

## Real-World Examples

### CRUD & Validation

```csharp
using Unio;
using Unio.Types;

public Unio<Created<int>, ValidationError, Conflict> CreateProduct(ProductDto dto)
{
    if (string.IsNullOrEmpty(dto.Name))
        return new ValidationError("Name is required");

    if (_repo.ExistsByName(dto.Name))
        return new Conflict();

    return new Created<int>(_repo.Insert(dto));
}
```

### State Machine

```csharp
using Unio;
using Unio.Types;

JobState state = new Pending();
state = new Success<JobResult>(result);

string status = state.Match(
    _       => "Pending...",
    success => $"Done: {success.Value}",
    error   => $"Failed: {error.Value}",
    _       => "Cancelled",
    _       => "Timed out");

[GenerateUnio]
public partial class JobState : UnioBase<Pending, Success<JobResult>, Error<string>, Cancelled, Unio.Types.Timeout>;
```

### Error Handling & Option Pattern

```csharp
using System.Globalization;
using Unio;
using Unio.Types;

Unio<int, FormatException, OverflowException> SafeParse(string input)
{
    try { return int.Parse(input, CultureInfo.InvariantCulture); }
    catch (FormatException ex) { return ex; }
    catch (OverflowException ex) { return ex; }
}

Unio<string, None> FindName(int id) =>
    _db.FindName(id) is { } name ? name : new None();
```

<a id="native-aot"></a>

## Native AOT and trimming

`Unio`, `Unio.Types`, and `Unio.Extensions` also verify reference AOT metadata on .NET 10 and later. `Unio.AspNetCore` keeps code analysis enabled and uses native execution tests for its framework references.

For Minimal API response bodies, pass a source-generated context to `ToHttpResult(ApiJsonContext.Default)` or register it with `ConfigureHttpJsonOptions`. Register the **response body types**, including concrete derived types. [ASP.NET Core JSON configuration](src/Unio.AspNetCore/readme.md)

CI publishes and runs the [console smoke test](samples/Unio.NativeAot/), the [HTTP smoke test](samples/Unio.AspNetCore.NativeAot/), and the [full API analysis app](tests/Unio.AotCompatibility/) on Linux and Windows. With the [Native AOT toolchain](https://learn.microsoft.com/dotnet/core/deploying/native-aot/#prerequisites) installed, publish and run the checks as follows.

```shell
dotnet publish samples/Unio.NativeAot -c Release -f net11.0 -r linux-x64 -o artifacts/aot/core
./artifacts/aot/core/Unio.NativeAot

dotnet publish samples/Unio.AspNetCore.NativeAot -c Release -f net11.0 -r linux-x64 -o artifacts/aot/http
./artifacts/aot/http/Unio.AspNetCore.NativeAot --smoke

dotnet publish tests/Unio.AotCompatibility -c Release -f net11.0 -r linux-x64 -o artifacts/aot/analysis
./artifacts/aot/analysis/Unio.AotCompatibility
```

On Windows use `win-x64` and run the `.exe`.

## Build and test

Install the .NET 11 SDK pinned in [global.json](global.json). To run all targets, also install the .NET 8, 9, and 10 runtimes, including ASP.NET Core.

```shell
dotnet build -c Release
dotnet test -c Release --no-build
```

CI requires 100% aggregate line and branch coverage. Run the same check in PowerShell:

```powershell
dotnet test -c Release --coverlet --results-directory TestResults
./eng/Assert-CodeCoverage.ps1 -ResultsDirectory TestResults -Threshold 100
```

The [quality guide](docs/quality.md) covers API compatibility, isolated NuGet consumers, mutation tests and ARM64 regression checks. See [wide pipelines](docs/wide-pipelines.md) for the generated operators.

After updating the code generator, regenerate the checked-in union types:

```shell
dotnet run --project tools/Unio.CodeGen --framework net11.0 -- src/Unio src/Unio.AspNetCore/MinimalApi/UnioResultExtensions.Generated.cs src/Unio.Serialization.SystemTextJson/UnioJsonConverter.Generated.cs src/Unio.Extensions/WidePipelineExtensions.Generated.cs
```

| Target | Default C# version | Used for |
| --- | --- | --- |
| `net8.0` | 12 | Runtime packages and tests |
| `net9.0` | 13 | Runtime packages and tests |
| `net10.0` | 14 | Runtime packages and tests |
| `net11.0` | 15 | Runtime packages, tests, and C# 15 benchmarks |
| `netstandard2.0` | Repository compiler setting | Source generator, analyzers and IDE fixes |

## Release

The [main workflow](.github/workflows/main-build.yml) builds, tests, and attaches NuGet packages to a draft release. [Publishing the release](.github/workflows/release-publish.yml) sends the packages to NuGet.org through Trusted Publishing.

## Benchmarks

Run all benchmarks or select a comparison.

```shell
dotnet run -c Release --project perf/Unio.Benchmarks --framework net11.0 -- --filter "*"
```

| Filter | Workload |
| --- | --- |
| `*UnioVsBuiltInUnionBenchmarks*` | Construction, matching, extraction, and equality against C# 15 `union` |
| `*UnioPatternMatchingBenchmarks*` | Native `switch` and delegate-based `Match` at different arities and case positions |
| `*PipelineBenchmarks*` | HTTP, async completion and suspension, large structs, formatting and randomized cases |
| `*WideUnionBenchmarks*` | Construction of 2-, 8- and 20-case unions, mapping, picking, equality, hashing and typed reads |
| `*GeneratorBenchmarks*` | First generation and unrelated edits with 10, 100 and 1,000 classes or 100 readonly structs |
| `*ConstructionBenchmarks*`, `*SlotFactoryBenchmarks*` | Implicit conversions, constructors and explicit slot selection |
| `*JsonReadBenchmarks*` | JSON document and UTF-8 reader allocations |
| `*AnalyzerBenchmarks*` | Flow analysis for 1, 100 and 1,000 guarded reads |
| `*ColdStartBenchmarks*` | First type miss including JIT and static initialization in a fresh process |

See [measurements and JIT analysis](docs/benchmarks/readme.md) for reproduction commands and hardware details. Run `./eng/Measure-Jit.ps1` after building the benchmarks in Release for .NET 11.

Use `--verify-allocations` in place of the benchmark filter for the CI allocation check. The Native AOT job reports binary sizes and median process times including smoke checks and shutdown.

### Storage and matching

| Design | Unio | C# 15 `union` declaration |
| --- | --- | --- |
| Declaration | Generic struct or source-generated class | Named language declaration |
| Storage | One typed field per case and a discriminator | One object reference in the default compiler-generated struct |
| Struct size | Grows with the case fields and alignment | Size of one object reference |
| Value-type creation | Typed storage requires no boxing | Stores a boxed copy |
| Matching | `Match` and `Switch` on all Unio targets, native patterns on .NET 11 | Native patterns on .NET 11 |
| Equality and formatting | Typed equality, hashing, and span formatting | Default struct behavior unless the declaration supplies members |

### C# 15 built-in union results

This snapshot measures the listed methods on one machine. The pre-existing-instance rows compare delegate-based Unio `Match` with C# `switch`. Run the pattern-matching suite to measure native `switch` on Unio.

The run used BenchmarkDotNet `ShortRun`, .NET 11.0.1, X64 RyuJIT x86-64-v4, and an AMD Ryzen 9 9950X.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/benchmarks/unio-vs-builtin-union-net11-dark.svg">
  <img src="docs/benchmarks/unio-vs-builtin-union-net11.svg" alt="Column charts comparing Unio and C# 15 built-in union on .NET 11 for mean time per call (ns) and allocated memory per call (B). Exact values follow in the table.">
</picture>

| Category | Method | Mean | Ratio | Allocated |
| --- | --- | ---: | ---: | ---: |
| **Create (Value Type)** | `Unio_Create_Int` | 0.91 ns | 1.00 | 0 B |
| | `BuiltIn_Create_Int` | 1.91 ns | 2.09 | 24 B |
| **Create (5-Arity Value Type)** | `Unio_Create_5Arity` | 0.92 ns | 1.00 | 0 B |
| | `BuiltIn_Create_5Arity` | 1.90 ns | 2.07 | 24 B |
| **Create (Reference Type)** | `Unio_Create_String` | 0.92 ns | 1.00 | 0 B |
| | `BuiltIn_Create_String` | 0.91 ns | 0.99 | 0 B |
| **Round-trip (Create `int` + Match)** | `Unio_CreateAndMatch_Int` | 1.48 ns | 1.00 | 0 B |
| | `BuiltIn_CreateAndSwitch_Int` | 2.06 ns | 1.40 | 24 B |
| **Type Check & Extract (Hit)** | `Unio_TryGetT0_Hit` | 0.91 ns | 1.00 | 0 B |
| | `BuiltIn_IsPattern_Hit` | 0.91 ns | 1.00 | 0 B |
| **Type Check & Extract (Miss)** | `Unio_TryGetT1_Miss` | 0.91 ns | 1.00 | 0 B |
| | `BuiltIn_IsPattern_Miss` | 0.91 ns | 1.00 | 0 B |
| **Match (2-Arity, pre-existing)** | `Unio_Match_2Arity` | 1.12 ns | 1.00 | 0 B |
| | `BuiltIn_Switch_2Arity` | 0.94 ns | 0.84 | 0 B |
| **Match (5-Arity, pre-existing)** | `Unio_Match_5Arity` | 1.51 ns | 1.00 | 0 B |
| | `BuiltIn_Switch_5Arity` | 0.94 ns | 0.62 | 0 B |
| **Match with Local State (2-Arity)** | `Unio_Match_WithState_2Arity` | 1.48 ns | 1.00 | 0 B |
| | `BuiltIn_Switch_WithLocal_2Arity` | 1.47 ns | 0.99 | 0 B |
| **Equality** | `Unio_Equals` | 0.93 ns | 1.00 | 0 B |
| | `BuiltIn_Equals` | 18.05 ns | 19.39 | 80 B |

## License

[MIT + NO CLAUDE License (MITNC-1.0)](LICENSE) · Maintained by [Benjamin Abt](https://github.com/BenjaminAbt). Unio was inspired by [OneOf](https://github.com/mcintyre321/OneOf).
