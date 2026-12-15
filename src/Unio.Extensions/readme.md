# Unio.Extensions

![Unio logo](https://raw.githubusercontent.com/BenjaminAbt/Unio/main/res/unio.png)

Compose two-case results with `Task` or `ValueTask` and use typed synchronous operators for unions with up to 20 cases.

Targets .NET 8, .NET 9, .NET 10 and .NET 11. Compatible with Native AOT and trimming; reference AOT metadata is verified on .NET 10 and newer.

## Features

- Branch mapping: `MapT0`, `MapT1`, `BindT0`, `BindT1`
- Async branch mapping: `BindT0Async`, `BindT1Async` (`Task`)
- Side-effects: `TapT0`, `TapT1`, `TapT0Async`, `TapT1Async`
- Recovery: `RecoverT0`, `RecoverT1`
- Validation guards: `EnsureT0`, `EnsureT1`
- Folding: `Fold`, `FoldAsync` (`Task`)
- Branch observation: `OnT0`, `OnT1`
- TryPick helpers: `PickT0Or`, `PickT1Or`
- Dual mapping: `BiMap`
- LINQ support: `Select`, `SelectMany`
- Result bridges: `ToResult`, `FromResult`

## Quick Start

```csharp
using Unio;
using Unio.Extensions;

Unio<int, string> value = "invalid";

int normalized = value
    .TapT1(static error => Console.WriteLine(error))
    .EnsureT1(static e => e.Length < 20, static _ => -1)
    .RecoverT1(static _ => -1);
```

## Async Pipeline

```csharp
using Unio;
using Unio.Extensions;

Unio<int, string> value = 21;

Unio<double, string> mapped = await value.BindT0Async(static i => Task.FromResult(i * 2.0));
Unio<double, string> result = await mapped.TapT0Async(static d =>
    {
        Console.WriteLine($"computed: {d}");
        return Task.CompletedTask;
    });
```

## LINQ Query Syntax

```csharp
using Unio;
using Unio.Extensions;

Unio<int, string> left = 4;

Unio<int, string> sum =
    from x in left
    from y in (Unio<int, string>)(x * 3)
    select x + y;
```

## Result Bridge

```csharp
using Unio;
using Unio.Extensions;
using Unio.Types;

Unio<int, string> value = 42;

Unio<Result<int>, Error<string>> wrapped = value.ToResult();
Unio<int, string> roundtrip = wrapped.FromResult();
```

## Fallible steps and collections

```csharp
static Unio<int, string> Parse(string s)
    => int.TryParse(s, out int n) ? n : "invalid";

static Unio<long, string> Positive(int n)
    => n > 0 ? (long)n : "expected a positive value";

var result = Parse("42").FlatMapT0(Positive);
var values = new[] { "42", "7" }.Traverse(Parse);
var inputs = new[] { Parse("bad"), Parse("42") };
var firstError = inputs.Sequence();
var (numbers, errors) = inputs.Partition();
```

- `FlatMapT0` and `FlatMapT1` compose union-returning functions. Existing `BindT0` and `BindT1` map ordinary return values. `Flatten` removes one nested success layer with the same error type.
- `Zip` pairs successes or returns the leftmost error. `WhereT0` replaces a rejected success. `GetT0OrThrow` converts an error into a caller-selected exception.
- `MatchOr` uses a shared fallback for omitted handlers. `MapAll` transforms either case. `OfT0` lazily enumerates successes.
- `Sequence` and `Traverse` enumerate once and stop at the first failure. `Partition` consumes all items, preserving relative order.
- `BindT0ValueAsync`, `BindT1ValueAsync`, `TapT0ValueAsync`, `TapT1ValueAsync`, `FoldValueAsync` and `SwitchValueAsync` take ValueTask callbacks. Await each result once. A skipped branch invokes no callback.

## Cancellable pipelines

Use `value.FlatMapT0Async(Validate, token).FlatMapT0Async(Save, token).TapT0Async(Notify, token)` with callbacks that take the payload and a cancellation token and return a ValueTask. Await the final result once. Recover and Ensure have synchronous and asynchronous variants. ZipAsync takes a lazy right-side factory.

SequenceAsync and TraverseAsync stop at the first failure. PartitionAsync retains both groups. SequenceSpan and CopyT0To work with ReadOnlySpan inputs. Try and TryAsync take an explicit exception type and mapper. Cancellation always propagates.

## Compose three to twenty cases

`MatchOr` calls the active handler or the fallback if that handler is absent. `MapAll` takes one transformation per slot. `FlatMapTn` can change the selected payload type while preserving the other case types.

```csharp
using Unio;
using Unio.Extensions;

var lookup = Unio<int, string, bool>.FromT1("pending");
string label = lookup.MatchOr(
    static () => "unavailable",
    whenT0: static id => $"Item {id}",
    whenT1: static state => state); // "pending"
```
