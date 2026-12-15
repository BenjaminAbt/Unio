# Construction and ValueTask measurements

BenchmarkDotNet 0.16.0-preview.2, SDK 11.0.101, .NET 11.0.1 x64, Windows 10, Ryzen 9 9950X. Construction measurements used three launches with five warmups and twelve measured iterations each. ValueTask measurements used one launch with three warmups and three measured iterations. The tables report means.

```powershell
dotnet run -c Release -f net11.0 --project perf/Unio.Benchmarks -- --filter '*ConstructionBenchmarks*' '*SlotFactoryBenchmarks*' --launchCount 3 --warmupCount 5 --iterationCount 12
dotnet run -c Release -f net11.0 --project perf/Unio.Benchmarks -- --filter '*PipelineBenchmarks.Bind*' '*PipelineBenchmarks.Fold*' '*PipelineBenchmarks.Switch*' '*PipelineBenchmarks.ValueTaskCompleted*' '*PipelineBenchmarks.ValueTaskSuspended*'
```

All nine construction probes use the same integer payload and allocate zero managed bytes. The two-case probe uses slot 0. The larger probes use slot 6.

| Cases | Implicit | Typed constructor | Slot factory |
|---|---:|---:|---:|
| 2 | 0.9034 ns | 0.9034 ns | 0.9020 ns |
| 8 | 1.1676 ns | 0.9144 ns | 0.9166 ns |
| 20 | 1.8694 ns | 1.0182 ns | 2.207 ns |

Implicit conversions and the 20-case slot factories use the indexed constructor. Other slot factories call the typed constructors. The 20-case factory timings clustered around several values, with a median of 2.142 ns. Code generation and inlining at each call site affect the timings. The creation probes in [the main benchmark notes](readme.md#wide-unions) use the implicit conversion.

| Operator | Completed | Completed allocated | Suspended | Suspended allocated |
|---|---:|---:|---:|---:|
| Tap | 11.46 ns | 0 B | 311.00 ns | 251 B |
| Bind | 13.67 ns | 0 B | 313.51 ns | 243 B |
| Fold | 8.16 ns | 0 B | 211.57 ns | 104 B |
| Switch | 2.13 ns | 0 B | 223.70 ns | 96 B |

Fold and Switch directly return the active callback's ValueTask. Bind and Tap consume a successful completion once and defer the asynchronous state machine to the slow path. Suspended callbacks include the scheduling cost of Task.Yield. The allocation check also exercises 100,000 calls per synchronous path after warmup.
