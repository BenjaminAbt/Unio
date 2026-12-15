// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

using BenchmarkDotNet.Attributes;
using Small = Unio.Unio<int, string>;
using Medium = Unio.Unio<decimal, System.Guid, System.DateTimeOffset, System.Int128, System.UInt128, long, int, string>;
using Large = Unio.Unio<decimal, System.Guid, System.DateTimeOffset, System.Int128, System.UInt128, long, int, string,
    byte, bool, ushort, uint, ulong, System.DateTime, System.TimeSpan, double, float, char, short, sbyte>;

namespace Unio.Benchmarks;

[MemoryDiagnoser]
[ShortRunJob]
public class SlotFactoryBenchmarks
{
    private readonly int _input = 42;

    [Benchmark] public Small Factory2() => Small.FromT0(_input);
    [Benchmark] public Medium Factory8() => Medium.FromT6(_input);
    [Benchmark] public Large Factory20() => Large.FromT6(_input);
}
