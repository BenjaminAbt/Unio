// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

#if NET11_0_OR_GREATER
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Engines;

namespace Unio.Benchmarks;

// One invocation per fresh process captures the first cross-slot type check, including JIT costs.
[SimpleJob(RunStrategy.ColdStart, launchCount: 8, warmupCount: 0, iterationCount: 1, invocationCount: 1)]
public class ColdStartBenchmarks
{
    private readonly Unio<int, string, long, bool, Guid> _value = Guid.Empty;

    [Benchmark(Baseline = true)]
    public bool SlotMiss() => _value.TryGetT0(out _);

    [Benchmark]
    public bool FirstTypeMiss() => _value.TryGetValue(out int _);
}
#endif
