// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

using BenchmarkDotNet.Attributes;
using Small = Unio.Unio<int, string>;
using Medium = Unio.Unio<decimal, System.Guid, System.DateTimeOffset, System.Int128, System.UInt128, long, int, string>;
using Large = Unio.Unio<decimal, System.Guid, System.DateTimeOffset, System.Int128, System.UInt128, long, int, string,
    byte, bool, ushort, uint, ulong, System.DateTime, System.TimeSpan, double, float, char, short, sbyte>;

namespace Unio.Benchmarks;

[MemoryDiagnoser]
[ShortRunJob]
public class ConstructionBenchmarks
{
    private readonly int _input = 42;

    [Benchmark] public Small Implicit2() => _input;
    [Benchmark] public Small Explicit2() => new(_input);
    [Benchmark] public Medium Implicit8() => _input;
    [Benchmark] public Medium Explicit8() => new(_input);
    [Benchmark] public Large Implicit20() => _input;
    [Benchmark] public Large Explicit20() => new(_input);
}
