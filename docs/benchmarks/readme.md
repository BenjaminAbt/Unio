# Benchmarks

[Construction paths and ValueTask completion measurements](Construction-and-ValueTask.md)

The [main benchmark guide](../../readme.md#benchmarks) also covers comparisons with built-in C# unions.

## Reproduction

Run these commands from the repository root with the .NET 11 SDK and PowerShell 7.

```powershell
dotnet build perf/Unio.Benchmarks -c Release -f net11.0
$bench = 'perf/Unio.Benchmarks/bin/Release/net11.0/Unio.Benchmarks.dll'
dotnet $bench --filter '*PipelineBenchmarks*' '*GeneratorBenchmarks*' '*ColdStartBenchmarks*' '*WideUnionBenchmarks*'
dotnet $bench --filter '*WideUnionBenchmarks.Create20*' --launchCount 3 --iterationCount 12 --warmupCount 5
dotnet $bench --filter '*ConstructionBenchmarks*' '*SlotFactoryBenchmarks*'
dotnet $bench --filter '*JsonReadBenchmarks*' '*AnalyzerBenchmarks*'
dotnet $bench --verify-allocations
./eng/Measure-Jit.ps1
```

Local measurements used BenchmarkDotNet 0.16.0-preview.2 on Windows 10 x64, AMD Ryzen 9 9950X, SDK 11.0.100 and .NET 11.0.0 RyuJIT. ShortRun used one process with three warmups and three measurement iterations. The cold start job used eight fresh processes. Error is half the 99.9% confidence interval. A dash in the allocation column means no managed allocation was detected. Recheck on the target hardware before making latency decisions.

## Choosing a comparison

- Run construction and slot factory benchmarks together to compare implicit conversions, typed constructors and slot factories at 2, 8 and 20 cases.
- Compare `Document` and `Reader` in the JSON suite using both elapsed time and allocated bytes.
- Use the analyzer suite to measure how analysis scales from 1 to 1,000 guarded reads.

For ARM64 results, open the **Library quality** workflow artifacts. Compare the base and candidate from the same run. The [quality guide](../quality.md) explains the timing and NativeAOT size thresholds.

## Wide unions

The same probes ran on the core library from `194655c` and on the updated library. To reproduce the baseline, copy the benchmark entry point, `WideUnionBenchmarks.cs` and the JIT script into a checkout of that revision. The three closed generic structs occupy 16, 112 and 160 bytes on this host. The 20-case sample contains value types and one reference. Creation stores an integer in slot six, except for the two-case sample where it uses slot zero. Mapping increments that integer on a hit and preserves a string on a miss. Picking removes slot zero and reads the remaining integer at slot five.

| Method | Baseline mean (ns) | Updated mean (ns) | Baseline JIT bytes | Updated JIT bytes |
| --- | ---: | ---: | ---: | ---: |
| Create2 | 0.9226 | 0.9357 | 19 | 19 |
| Create8 | 1.1270 | 0.9340 | 60 | 42 |
| Create20 | 2.1451 | 3.6972 | 379 | 35 |
| MapHit20 | 38.7589 | 2.8895 | 581 | 296 |
| MapMiss20 | 37.6699 | 7.7583 | 528 | 243 |
| Pick20 | 17.9362 | 1.1163 | 5309 | 335 |
| Equals20 | 3.6552 | 3.5383 | 990 | 990 |
| Hash20 | 0.9598 | 0.9651 | 640 | 640 |
| Read20 | 0.9501 | 0.9125 | 360 | 52 |

Both versions measured zero managed allocations throughout. The short Create20 run had a large error margin. Repeating that probe on each version with three launches, five warmups and twelve measured iterations per launch gave **2.018 ± 0.077 ns before and 3.084 ± 0.071 ns after**. BenchmarkDotNet flagged a multimodal distribution for the baseline. Construction alone is slower for this layout. Check creation-heavy workloads separately. Small differences in equality, hashing and reading are within measurement noise.

### JIT and inlining

The script checks probe results, saves the assembly listing under `artifacts` and reports the JIT's three inlining counters. It disables tiered compilation for that process to inspect optimized code. BenchmarkDotNet runs separately with normal tiering. Byte counts cover individual method bodies, excluding any separately compiled callees. Exact sizes vary with call encoding across processes. For example, Read20 used either 46 or 52 bytes depending on how the JIT addressed the exception helper.

- Creation now clears the destination once and sets the tag and active field. Both the conversion and typed constructor inline for Create20. The baseline had one single-block inlinee and prepared arguments for a separate constructor. The updated 112-byte layout uses vector stores. The 160-byte layout uses a clearing loop. An experiment with compiler-generated field-by-field initialization measured 5.25 ns for Create20 and 25.54 ns for MapHit20.
- Both map probes call the same separately compiled `MapT6<int>`. Its body shrank from 7,256 to 2,975 bytes after changing construction and to 1,165 bytes with a direct return per switch arm. The final body has 20 single-block inlinees and writes the result directly into the return buffer.
- Pick20 went from 21 to 38 single-block inlinees. The remainder uses the new constructors. Typed reads keep exception construction in a separate cold helper. Read20 inlines the accessor and calls that helper only on failure.

## HTTP, async pipelines and formatting

The HTTP methods create a result without executing it or serializing the response. `MarkerBoxed` preserves the old object-based dispatch. Both marker methods use the same `NotFound` value. `TaskSkipped` and `ValueTaskSkipped` observe slot zero while slot one is active. Suspended operations force a yield, so scheduler noise is included.

| Method             | Mean        | Error       | StdDev     | Gen0   | Allocated |
|------------------- |------------:|------------:|-----------:|-------:|----------:|
| Marker             |   2.6129 ns |   0.1215 ns |  0.0067 ns |      - |         - |
| MarkerBoxed        |   3.1966 ns |   1.1575 ns |  0.0634 ns | 0.0014 |      24 B |
| Payload            |   3.6406 ns |   0.2863 ns |  0.0157 ns | 0.0014 |      24 B |
| ExtendedError      |  12.2251 ns |   1.2650 ns |  0.0693 ns | 0.0100 |     168 B |
| TaskSkipped        |  10.3302 ns |   7.5137 ns |  0.4118 ns | 0.0048 |      80 B |
| ValueTaskSkipped   |   8.4718 ns |   0.5151 ns |  0.0282 ns |      - |         - |
| ValueTaskCompleted |  13.2014 ns |  16.1816 ns |  0.8870 ns |      - |         - |
| TaskCompleted      |  11.0325 ns |   4.7350 ns |  0.2595 ns | 0.0048 |      80 B |
| TaskSuspended      | 423.7023 ns | 510.4639 ns | 27.9802 ns | 0.0134 |     227 B |
| ValueTaskSuspended | 306.4146 ns | 603.9709 ns | 33.1057 ns | 0.0143 |     244 B |
| Utf8               |   7.4866 ns |   0.6473 ns |  0.0355 ns |      - |         - |
| Utf16              |   6.0422 ns |   0.1209 ns |  0.0066 ns |      - |         - |
| RandomMatch        |   1.5285 ns |   0.1268 ns |  0.0069 ns |      - |         - |
| ByValue            |   3.6246 ns |   0.4441 ns |  0.0243 ns |      - |         - |
| ByReference        |   1.8178 ns |   0.0721 ns |  0.0040 ns |      - |         - |
| Equality           |   1.8737 ns |   0.4842 ns |  0.0265 ns |      - |         - |
| TryPick            |   0.9533 ns |   0.7182 ns |  0.0394 ns |      - |         - |
| Map                |   2.5437 ns |   0.7037 ns |  0.0386 ns |      - |         - |

The marker, skipped tap and synchronously completed tap save 24, 80 and 80 bytes respectively. Their timing intervals overlap. The suspended ValueTask sample allocated more than the Task sample. The by-reference probe passes the 112-byte value across a non-inlined call. The formatting probes use different payloads, a string for UTF-8 and an integer for UTF-16.

CI warms each of five paths and checks the current thread for allocations over 100,000 calls each. The checks cover marker dispatch, both synchronous ValueTask paths, randomized matching and UTF-8 string formatting with a nonempty format.

## Source generation

Each input declares named unions in separate syntax trees. `Cold` creates a generator driver and runs it. `UnrelatedEdit` reuses a warmed driver and adds a syntax tree declaring an unrelated class.

| Method        | Count | Mean        | Error        | StdDev    | Gen0      | Gen1      | Gen2     | Allocated   |
|-------------- |------ |------------:|-------------:|----------:|----------:|----------:|---------:|------------:|
| **Cold**          | **10**    |    **133.0 μs** |     **96.62 μs** |   **5.30 μs** |   **22.2168** |    **5.3711** |        **-** |   **362.86 KB** |
| UnrelatedEdit | 10    |    104.4 μs |     14.11 μs |   0.77 μs |    1.7090 |         - |        - |    27.94 KB |
| **Cold**          | **100**   |  **1,328.0 μs** |    **334.97 μs** |  **18.36 μs** |  **214.8438** |   **80.0781** |        **-** |  **3528.84 KB** |
| UnrelatedEdit | 100   |    911.4 μs |    101.94 μs |   5.59 μs |   12.6953 |    0.9766 |        - |   220.88 KB |
| **Cold**          | **1000**  | **24,715.2 μs** |  **4,776.14 μs** | **261.80 μs** | **2468.7500** | **1375.0000** | **312.5000** | **35371.92 KB** |
| UnrelatedEdit | 1000  | 11,597.0 μs | 11,378.33 μs | 623.68 μs |  125.0000 |   31.2500 |        - |  2196.94 KB |

At 1,000 declarations an unrelated edit allocated about 6% of the memory used by a fresh run. The edit still incurs compiler and driver costs.

## First miss

Each sample includes the first call in a fresh benchmark process with no warmup. The union holds a Guid. `SlotMiss` checks the slot directly and `FirstTypeMiss` searches for an integer via `TryGetValue`. These numbers include JIT and initialization costs. They do not predict steady-state lookup times.

| Method        | Mean      | Error    | StdDev    | Ratio | RatioSD |
|-------------- |----------:|---------:|----------:|------:|--------:|
| SlotMiss      |  61.25 μs | 11.42 μs |  5.974 μs |  1.00 |    0.00 |
| FirstTypeMiss | 350.86 μs | 27.91 μs | 14.599 μs |  5.77 |    0.52 |

BenchmarkDotNet warns about short iterations for both cold start cases. A single invocation per process keeps the first call isolated.

## Follow-up on large implicit conversions

The earlier tables describe the initial change in da96b1b. On the same Windows x64 host, passing inactive fields as default arguments for implicit conversions brought Create20 down from **3.084 ± 0.071 ns to 1.960 ± 0.029 ns** with the three-launch command above. This trades more JIT code for throughput (373 bytes versus 35). Explicit typed constructors still clear the destination once. Map and TryPick build their results via those constructors, keeping their generated code small.

The nine ShortRun means in ns were Create2 0.919, Create8 1.159, Create20 1.882, MapHit20 2.823, MapMiss20 8.568, Pick20 0.975, Equals20 3.630, Hash20 0.979 and Read20 0.945. All nine reported zero managed allocations. Create8 and MapMiss20 were higher than the previous means with overlapping error intervals. Recheck on each target architecture.
