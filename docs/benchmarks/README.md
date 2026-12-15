# Benchmarks

The main README contains the [benchmark commands](../../README.md#benchmarks) and [C# 15 built-in union results](../../README.md#c-15-built-in-union-results).

## Pipeline measurements

The following local snapshot used BenchmarkDotNet ShortRun on Windows x64, .NET 11.0.0, Release. Each marker comparison builds a result for the same `Unio<int, NotFound>`. The original runtime-type dispatch is retained in the benchmark. The async comparison skips a T0 observation on a T1 value. These measurements exclude HTTP execution and JSON serialization.

| Method | Mean | Allocated per operation |
| --- | ---: | ---: |
| MarkerBoxed | 3.30 ns | 24 B |
| Marker | 2.79 ns | 0 B |
| TaskSkipped | 10.46 ns | 80 B |
| ValueTaskSkipped | 9.02 ns | 0 B |

The confidence intervals for elapsed time overlap. The allocation differences are the reliable outcome here. A separate run of the wide-struct extraction methods measured 2.13 ns by value and 2.14 ns by readonly reference.

```shell
dotnet run -c Release -f net11.0 --project perf/Unio.Benchmarks -- --filter "*PipelineBenchmarks.Marker*" "*PipelineBenchmarks.*Skipped" "*PipelineBenchmarks.By*"
dotnet run -c Release -f net11.0 --project perf/Unio.Benchmarks -- --verify-allocations
```

The CI allocation check warms each operation before measuring 100,000 calls on the current thread. It covers the HTTP marker, skipped and synchronously completed ValueTask taps, random matching and UTF-8 string formatting with a nonempty format.
