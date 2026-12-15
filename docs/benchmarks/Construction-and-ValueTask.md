# Construction and ValueTask measurements

BenchmarkDotNet ShortRun, .NET 11.0.0 x64, Windows, Ryzen 9 9950X. One launch, three warmups and three measured iterations. These are sample means from the combined PR worktree. Concurrent build activity and short runs make small differences unreliable. In particular the 20-case factory measurement has a large error margin. Rerun on an idle target before making a throughput claim.

```powershell
dotnet run -c Release -f net11.0 --project perf/Unio.Benchmarks -- --filter '*ConstructionBenchmarks*' '*SlotFactoryBenchmarks*' '*PipelineBenchmarks.Bind*' '*PipelineBenchmarks.Fold*' '*PipelineBenchmarks.Switch*' '*PipelineBenchmarks.ValueTaskCompleted*' '*PipelineBenchmarks.ValueTaskSuspended*'
```

All nine construction probes use the same integer payload and allocate zero managed bytes. The two-case probe uses slot 0. The larger probes use slot 6.

| Cases | Implicit | Typed constructor | Slot factory |
|---|---:|---:|---:|
| 2 | 1.191 ns | 1.027 ns | 0.948 ns |
| 8 | 2.152 ns | 1.428 ns | 0.994 ns |
| 20 | 2.228 ns | 0.950 ns | 3.375 ns |

The implicit conversion uses the wide construction optimization. Factories forward to typed constructors. Code generation and inlining at each call site affect the timings. The historical before/after measurements in [the main benchmark notes](README.md) apply specifically to the implicit conversion.

| Operator | Completed | Completed allocated | Suspended | Suspended allocated |
|---|---:|---:|---:|---:|
| Tap | 11.52 ns | 0 B | 437.17 ns | 247 B |
| Bind | 14.86 ns | 0 B | 355.12 ns | 242 B |
| Fold | 8.28 ns | 0 B | 282.43 ns | 104 B |
| Switch | 2.14 ns | 0 B | 316.05 ns | 96 B |

Fold and Switch directly return the active callback's ValueTask. Bind and Tap consume a successful completion once and defer the asynchronous state machine to the slow path. Suspended callbacks include the scheduling cost of Task.Yield. The allocation check also exercises 100,000 calls per synchronous path after warmup.
