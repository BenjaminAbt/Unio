// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;
using Small = Unio.Unio<int, string>;
using Medium = Unio.Unio<decimal, System.Guid, System.DateTimeOffset, System.Int128, System.UInt128, long, int, string>;
using Large = Unio.Unio<decimal, System.Guid, System.DateTimeOffset, System.Int128, System.UInt128, long, int, string,
    byte, bool, ushort, uint, ulong, System.DateTime, System.TimeSpan, double, float, char, short, sbyte>;

namespace Unio.Benchmarks;

[MemoryDiagnoser]
[ShortRunJob]
public class WideUnionBenchmarks
{
    private readonly int _input = 42;
    private readonly Large _large = 42;
    private readonly Large _other = 43;
    private readonly Large _text = "second";

    [Benchmark] public Small Create2() => _input;
    [Benchmark] public Medium Create8() => _input;
    [Benchmark] public Large Create20() => _input;
    [Benchmark] public int MapHit20() => _large.MapT6(static n => n + 1).AsT6;
    [Benchmark] public string MapMiss20() => _text.MapT6(static n => n + 1).AsT7;
    [Benchmark] public int Pick20() => _large.TryPickT0(out _, out var rest) ? -1 : rest.AsT5;
    [Benchmark] public bool Equals20() => _large.Equals(_other);
    [Benchmark] public int Hash20() => _large.GetHashCode();
    [Benchmark] public int Read20() => _large.AsT6;

    // Exercise every probe in a single process for the JIT disassembly script.
    internal void Verify()
    {
        Console.WriteLine($"Storage: {Unsafe.SizeOf<Small>()}, {Unsafe.SizeOf<Medium>()}, {Unsafe.SizeOf<Large>()} bytes");
        if (Create2().AsT0 != _input || Create8().AsT6 != _input || Create20().AsT6 != _input ||
            MapHit20() != 43 || !string.Equals(MapMiss20(), "second", StringComparison.Ordinal) ||
            Pick20() != _input || Equals20() || Hash20() != _large.GetHashCode() || Read20() != _input)
            throw new InvalidOperationException("Unexpected wide union probe result.");
    }
}
