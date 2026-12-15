# Unio.Telemetry.OpenTelemetry

![Unio logo](https://raw.githubusercontent.com/BenjaminAbt/Unio/main/res/unio.png)

Install the package with `dotnet add package Unio.Telemetry.OpenTelemetry` and import `Unio.OpenTelemetry` in your C# code.

Callback failures and cancellations surface through the returned `ValueTask` with or without listeners. Argument validation and a token cancelled before invocation throw immediately.

Register `UnionTelemetry.SourceName` in the OpenTelemetry SDK via `AddSource` for tracing and `AddMeter` for metrics. Use `await UnionTelemetry.TraceAsync(Load, cancellationToken)` with a ValueTask-returning step. Slot zero means success. The four outcomes are success, failure, exception and cancelled. A pre-cancelled call never starts an operation. The package uses the platform ActivitySource and Meter so the host controls sampling, exporters and SDK version.

## Observe a two-case operation

Subscribe to `Unio.Pipelines` for spans and metrics. The `unio.pipeline` span and `unio.pipeline.calls` counter share the `unio.outcome` tag. The wrapper omits payloads and exception messages.

```csharp
using Unio;
using Unio.OpenTelemetry;

var result = await UnionTelemetry.TraceAsync(
    static token => ValueTask.FromResult(Unio<int, string>.FromT1("missing")));
Console.WriteLine(result.Index); // 1, recorded as failure when observed
```
