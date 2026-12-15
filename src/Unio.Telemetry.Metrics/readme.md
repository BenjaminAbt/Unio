# Unio.Telemetry.Metrics

![Unio logo](https://raw.githubusercontent.com/BenjaminAbt/Unio/main/res/unio.png)

Install `dotnet add package Unio.Telemetry.Metrics` for the built-in .NET metrics API on .NET 8–11. The package depends only on Unio. Your host chooses the listener or exporter.

## Count or time a result

```csharp
using Unio;
using Unio.Telemetry.Metrics;

var existing = Unio<int, string>.FromT0(42);
var counted = UnionMetrics.Record(existing);

var measured = await UnionMetrics.MeasureAsync(
    static token => ValueTask.FromResult(Unio<int, string>.FromT1("missing")),
    CancellationToken.None);
```

Subscribe to `UnionMetrics.MeterName` (`Unio.Metrics`) with a `MeterListener` or run `dotnet-counters monitor --process-id <pid> --counters Unio.Metrics` against a running application.

| Instrument | Kind | Measurements |
| --- | --- | --- |
| `unio.operations` | Counter | One per call to `Record` or started operation in `MeasureAsync` |
| `unio.operation.duration` | Histogram | Elapsed seconds for each operation in `MeasureAsync` |

Both instruments use a single tag, `unio.outcome`. Slot zero is `success` and slot one is `failure`, including stored nulls. A thrown exception records `exception` or `cancelled` and propagates to the caller. A token cancelled before invocation skips the operation and emits no measurements. Payloads and exception messages stay private.

Instrument each step once. Use `Unio.Telemetry.OpenTelemetry` for spans and its own pipeline counter. Wrapping the same step twice produces separate counts.
