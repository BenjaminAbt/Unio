# Unio.OpenTelemetry

Callback failures and cancellations surface through the returned `ValueTask` with or without listeners. Argument validation and a token cancelled before invocation throw immediately.

Register `UnionTelemetry.SourceName` in the OpenTelemetry SDK via `AddSource` for tracing and `AddMeter` for metrics. Use `await UnionTelemetry.TraceAsync(Load, cancellationToken)` with a ValueTask-returning step. Slot zero means success. The four outcomes are success, failure, exception and cancelled. A pre-cancelled call never starts an operation. The package uses the platform ActivitySource and Meter so the host controls sampling, exporters and SDK version.
