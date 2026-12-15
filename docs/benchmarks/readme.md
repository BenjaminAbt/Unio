# Benchmarks

[Construction paths and ValueTask completion measurements](Construction-and-ValueTask.md)

The [main benchmark guide](../../readme.md#benchmarks) also covers comparisons with built-in C# unions.

## Reproduction

Run these commands from the repository root with the .NET 11 SDK and PowerShell 7.

```powershell
dotnet build perf/Unio.Benchmarks -c Release -f net11.0
$bench = 'perf/Unio.Benchmarks/bin/Release/net11.0/Unio.Benchmarks.dll'
dotnet $bench --filter '*WideUnionBenchmarks*' --launchCount 3 --iterationCount 12 --warmupCount 5
dotnet $bench --filter '*PipelineBenchmarks*' '*GeneratorBenchmarks*' '*ColdStartBenchmarks*'
dotnet $bench --filter '*ConstructionBenchmarks*' '*SlotFactoryBenchmarks*' --launchCount 3 --warmupCount 5 --iterationCount 12
dotnet $bench --filter '*JsonReadBenchmarks*' '*AnalyzerBenchmarks*'
dotnet $bench --verify-allocations
./eng/Measure-Jit.ps1
```

The measurements on this page ran on Windows 10 x64 with an AMD Ryzen 9 9950X, SDK 11.0.101, .NET 11.0.1 RyuJIT and BenchmarkDotNet 0.16.0-preview.2.

| Section | Job |
| --- | --- |
| Wide unions | Three processes, each with five warmups and twelve measured iterations |
| HTTP, async pipelines and formatting | One process with three warmups and three measured iterations |
| Source generation | One process with three warmups and three measured iterations |
| JSON reading and analyzer diagnostics | One process with three warmups and three measured iterations |
| First miss | Eight fresh processes without warmup |

Error is half the 99.9% confidence interval. A dash in the allocation column means no managed allocation was detected. Recheck on the target hardware before making latency decisions.

## Choosing a comparison

- Run construction and slot factory benchmarks together to compare implicit conversions, typed constructors and slot factories at 2, 8 and 20 cases.
- Compare `Document` and `Reader` in the JSON suite using both elapsed time and allocated bytes.
- Use the analyzer suite to measure how analysis scales from 1 to 1,000 guarded reads.

For ARM64 results, open the **Library quality** workflow artifacts. Compare the base and candidate from the same run. The [quality guide](../quality.md) explains the timing and NativeAOT size thresholds.

## Wide unions

The three closed generic structs occupy 16, 112 and 160 bytes on this host. The 20-case sample contains value types and one reference. Creation uses the implicit conversion and stores an integer in slot six, except for the two-case sample where it uses slot zero. Mapping increments that integer on a hit and preserves a string on a miss. Picking removes slot zero and reads the remaining integer at slot five.

| Method | Mean (ns) | Error (ns) | JIT bytes | Allocated |
| --- | ---: | ---: | ---: | ---: |
| Create2 | 0.9155 | 0.0010 | 19 | - |
| Create8 | 1.1114 | 0.0026 | 60 | - |
| Create20 | 1.9001 | 0.0058 | 373 | - |
| MapHit20 | 2.8088 | 0.0068 | 272 | - |
| MapMiss20 | 8.7597 | 0.1609 | 231 | - |
| Pick20 | 0.9568 | 0.0026 | 323 | - |
| Equals20 | 3.4833 | 0.0536 | 975 | - |
| Hash20 | 0.9435 | 0.0014 | 588 | - |
| Read20 | 0.9144 | 0.0026 | 46 | - |

BenchmarkDotNet flags a multimodal distribution for MapMiss20.

### JIT and inlining

`Measure-Jit.ps1` checks probe results, saves the assembly listing under `artifacts` and reports the JIT's three inlining counters. It disables tiered compilation for that process to inspect optimized code. BenchmarkDotNet runs separately with normal tiering. Byte counts cover individual method bodies, excluding any separately compiled callees. Exact sizes vary with call encoding across processes.

- Implicit conversions pass the inactive fields as default arguments to a private constructor. The JIT inlines it for Create2 and Create8. Create20 calls it as a separate method.
- Typed constructors clear the destination once and set the tag and active field. Map and TryPick build their results through these constructors, which keeps the generated code small.
- MapHit20 and MapMiss20 call the same separately compiled `MapT6<int>`. Its body has 1,159 bytes and 20 single-block inlinees.
- Pick20 inlines `TryPickT0` and the constructors of the remainder, with 19 single-block inlinees.
- Read20 inlines the accessor. A separate cold helper constructs the exception and runs only on failure.

## HTTP, async pipelines and formatting

The HTTP methods create a result without executing it or serializing the response. `MarkerBoxed` dispatches on the boxed case value. Both marker methods use the same `NotFound` value. `TaskSkipped` and `ValueTaskSkipped` observe slot zero while slot one is active. Suspended operations force a yield, so scheduler noise is included.

| Method             | Mean        | Error       | StdDev    | Gen0   | Allocated |
|------------------- |------------:|------------:|----------:|-------:|----------:|
| Marker             |    2.800 ns |   0.5206 ns | 0.0285 ns |      - |         - |
| MarkerBoxed        |   3.3253 ns |   0.5993 ns | 0.0329 ns | 0.0014 |      24 B |
| Payload            |    3.843 ns |   1.5708 ns | 0.0861 ns | 0.0014 |      24 B |
| ExtendedError      |   11.415 ns |   4.1161 ns | 0.2256 ns | 0.0100 |     168 B |
| TaskSkipped        |  10.9692 ns |   7.6276 ns | 0.4181 ns | 0.0048 |      80 B |
| ValueTaskSkipped   |   8.6760 ns |   0.3096 ns | 0.0170 ns |      - |         - |
| ValueTaskCompleted |  11.4634 ns |   1.8992 ns | 0.1041 ns |      - |         - |
| TaskCompleted      |  10.8803 ns |   2.5531 ns | 0.1399 ns | 0.0048 |      80 B |
| TaskSuspended      | 274.1998 ns |  55.0197 ns | 3.0158 ns | 0.0138 |     230 B |
| ValueTaskSuspended | 310.9963 ns |  12.2960 ns | 0.6740 ns | 0.0148 |     251 B |
| Utf8               |   7.7453 ns |   1.2443 ns | 0.0682 ns |      - |         - |
| Utf16              |   6.6831 ns |   3.1759 ns | 0.1741 ns |      - |         - |
| RandomMatch        |   1.6042 ns |   0.1420 ns | 0.0078 ns |      - |         - |
| ByValue            |   2.0351 ns |   0.2547 ns | 0.0140 ns |      - |         - |
| ByReference        |   1.8853 ns |   0.2622 ns | 0.0144 ns |      - |         - |
| Equality           |   2.0606 ns |   0.2475 ns | 0.0136 ns |      - |         - |
| TryPick            |   0.9665 ns |   0.1137 ns | 0.0062 ns |      - |         - |
| Map                |   2.6646 ns |   0.0608 ns | 0.0033 ns |      - |         - |

`Marker` allocates nothing and `MarkerBoxed` allocates 24 bytes. The skipped and synchronously completed ValueTask taps allocate nothing, the matching Task taps allocate 80 bytes each. The timing intervals within each pair overlap. The suspended ValueTask sample allocates 251 bytes and the Task sample 230 bytes. The by-reference probe passes the 112-byte value across a non-inlined call. The formatting probes use different payloads, a string for UTF-8 and an integer for UTF-16.

CI warms nine paths and checks the current thread for allocations over 100,000 calls each. The checks cover marker dispatch, skipped and completed ValueTask taps, completed Bind, Fold and Switch operations, randomized matching, UTF-8 string formatting with a nonempty format and reading an integer JSON case with a reused contract.

## Source generation

Each input declares named unions in separate syntax trees. `Cold` creates a generator driver and runs it. `UnrelatedEdit` reuses a warmed driver and adds a syntax tree declaring an unrelated class.

The class benchmark uses `UnioBase<int, string>` with 10, 100 and 1,000 declarations.

| Method        | Count | Mean         | Error       | StdDev     | Gen0      | Gen1      | Gen2     | Allocated   |
|-------------- |------ |-------------:|------------:|-----------:|----------:|----------:|---------:|------------:|
| **Cold**          | **10**    |    **146.17 μs** |    **64.09 μs** |   **3.513 μs** |   **16.8457** |    **0.2441** |        **-** |    **278.4 KB** |
| UnrelatedEdit | 10    |     99.76 μs |    16.81 μs |   0.922 μs |    1.2207 |         - |        - |    21.54 KB |
| **Cold**          | **100**   |  **1,487.38 μs** |   **558.58 μs** |  **30.617 μs** |  **162.1094** |   **78.1250** |        **-** |  **2667.69 KB** |
| UnrelatedEdit | 100   |  1,070.79 μs |   347.23 μs |  19.033 μs |    7.8125 |         - |        - |   156.74 KB |
| **Cold**          | **1000**  | **25,466.73 μs** | **4,666.90 μs** | **255.808 μs** | **2031.2500** | **2000.0000** | **406.2500** | **26749.95 KB** |
| UnrelatedEdit | 1000  | 12,457.35 μs | 1,297.78 μs |  71.136 μs |   93.7500 |   31.2500 |        - |  1547.76 KB |

At 1,000 classes an unrelated edit allocates about 5.8% of the memory used by a fresh run. The edit still incurs compiler and driver costs.

The struct benchmark declares 100 readonly structs with the same two case types. All 100 share the same generic method signatures. The generator inserts the concrete case types when it emits each wrapper.

| Method        | Mean       | Error     | StdDev   | Gen0     | Gen1     | Allocated  |
|-------------- |-----------:|----------:|---------:|---------:|---------:|-----------:|
| Cold          | 1,387.9 μs | 246.59 μs | 13.52 μs | 277.3438 | 148.4375 | 4536.83 KB |
| UnrelatedEdit |   860.4 μs |  58.80 μs |  3.22 μs |   9.7656 |        - |  159.88 KB |

## JSON reading

Both probes read the integer 42 from the same UTF-8 envelope. `Document` parses a JSON document and reads its two properties. `Reader` deserializes a two-case union with a reused contract and the first case active. Creating the contract and encoding the input are outside the measurement.

| Method   | Mean     | Error    | StdDev  | Ratio | Gen0   | Allocated | Alloc Ratio |
|--------- |---------:|---------:|--------:|------:|-------:|----------:|------------:|
| Document | 141.1 ns | 16.60 ns | 0.91 ns |  1.00 | 0.0043 |      72 B |        1.00 |
| Reader   | 110.5 ns |  0.51 ns | 0.03 ns |  0.78 |      - |         - |        0.00 |

The reader compares the discriminator in the input buffer. Other payloads, such as strings, may allocate during deserialization.

## Analyzer diagnostics

Each invocation runs the analyzer on an existing compilation. A single method checks `u.IsT0` once before reading `u.AsT0` repeatedly. The measurement includes Roslyn analysis and diagnostic collection.

| Method  | Reads | Mean       | Error       | StdDev    | Gen0     | Gen1     | Gen2     | Allocated  |
|-------- |------ |-----------:|------------:|----------:|---------:|---------:|---------:|-----------:|
| **Analyze** | **1**     |   **329.3 μs** |    **37.32 μs** |   **2.05 μs** |   **7.3242** |   **0.9766** |        **-** |  **120.51 KB** |
| **Analyze** | **100**   |   **944.6 μs** |   **160.05 μs** |   **8.77 μs** |  **35.1563** |  **20.5078** |   **5.8594** |  **478.53 KB** |
| **Analyze** | **1000**  | **7,379.4 μs** | **3,795.40 μs** | **208.04 μs** | **320.3125** | **312.5000** | **117.1875** | **3786.96 KB** |

## First miss

Each sample includes the first call in a fresh benchmark process with no warmup. The union holds a Guid. `SlotMiss` checks the slot directly and `FirstTypeMiss` searches for an integer via `TryGetValue`. These numbers include JIT and initialization costs. They do not predict steady-state lookup times.

| Method        | Mean      | Error     | StdDev   | Ratio | RatioSD |
|-------------- |----------:|----------:|---------:|------:|--------:|
| SlotMiss      |  66.86 μs |  21.52 μs | 11.26 μs |  1.00 |    0.00 |
| FirstTypeMiss | 424.44 μs | 102.68 μs | 53.70 μs |  6.48 |    1.15 |

BenchmarkDotNet warns about short iterations for both cold start cases. A single invocation per process keeps the first call isolated.
