// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

#if NET11_0_OR_GREATER
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;

namespace Unio.Benchmarks;

/// <summary>Source-generated 5-arity named union (class) used to benchmark pattern matching through <c>UnioBase</c>.</summary>
[GenerateUnio]
public partial class NamedFiveUnion : UnioBase<int, string, bool, double, long>;

/// <summary>
/// C# 15 union pattern matching (<c>switch</c> on <see cref="Unio{T0,T1}"/>) vs. delegate-based <c>Match</c>.
/// The compiler lowers a union <c>switch</c> to sequential <c>TryGetValue</c> calls, so the active case's
/// position matters: the "last case" categories measure the worst case of that chain at arity 5 and 20.
/// </summary>
[MemoryDiagnoser]
[ShortRunJob]
[GroupBenchmarksBy(BenchmarkLogicalGroupRule.ByCategory)]
[CategoriesColumn]
public class UnioPatternMatchingBenchmarks
{
    private Unio<int, string, bool, double, long> _unio5Last;
    private BuiltInFiveUnion _builtIn5Last;
    private Unio<int, long, short, byte, sbyte, ushort, uint, ulong, float, double, decimal, char, bool, string, Guid, DateTime, TimeSpan, DateTimeOffset, Half, Int128> _unio20First;
    private Unio<int, long, short, byte, sbyte, ushort, uint, ulong, float, double, decimal, char, bool, string, Guid, DateTime, TimeSpan, DateTimeOffset, Half, Int128> _unio20Last;
    private NamedFiveUnion _namedFirst = null!;
    private NamedFiveUnion _namedLast = null!;

    [GlobalSetup]
    public void Setup()
    {
        _unio5Last = 42L;
        _builtIn5Last = 42L;
        _unio20First = 42;
        _unio20Last = (Int128)42;
        _namedFirst = 42;
        _namedLast = 42L;
    }

    // ──────────────────────────────────────────────
    //  5-Arity – active case is the last one (long)
    // ──────────────────────────────────────────────

    [BenchmarkCategory("Switch_5Arity_LastCase"), Benchmark(Baseline = true)]
    public int Unio_Match_5Arity_Last()
        => _unio5Last.Match(
            static i => i,
            static s => s.Length,
            static b => b ? 1 : 0,
            static d => (int)d,
            static l => (int)l);

    [BenchmarkCategory("Switch_5Arity_LastCase"), Benchmark]
    public int Unio_NativeSwitch_5Arity_Last()
        => _unio5Last switch
        {
            int i => i,
            string s => s.Length,
            bool b => b ? 1 : 0,
            double d => (int)d,
            long l => (int)l,
        };

    [BenchmarkCategory("Switch_5Arity_LastCase"), Benchmark]
    public int BuiltIn_Switch_5Arity_Last()
        => _builtIn5Last switch
        {
            int i => i,
            string s => s.Length,
            bool b => b ? 1 : 0,
            double d => (int)d,
            long l => (int)l,
            null => 0,
        };

    // ──────────────────────────────────────────────
    //  20-Arity – first and last case
    // ──────────────────────────────────────────────

    [BenchmarkCategory("Switch_20Arity_FirstCase"), Benchmark(Baseline = true)]
    public int Unio_Match_20Arity_First() => Match20(_unio20First);

    [BenchmarkCategory("Switch_20Arity_FirstCase"), Benchmark]
    public int Unio_NativeSwitch_20Arity_First() => Switch20(_unio20First);

    [BenchmarkCategory("Switch_20Arity_LastCase"), Benchmark(Baseline = true)]
    public int Unio_Match_20Arity_Last() => Match20(_unio20Last);

    [BenchmarkCategory("Switch_20Arity_LastCase"), Benchmark]
    public int Unio_NativeSwitch_20Arity_Last() => Switch20(_unio20Last);

    // ──────────────────────────────────────────────
    //  Named union (class via UnioBase) – first and last case
    // ──────────────────────────────────────────────

    [BenchmarkCategory("Named_5Arity_FirstCase"), Benchmark(Baseline = true)]
    public int Named_Match_5Arity_First() => MatchNamed(_namedFirst);

    [BenchmarkCategory("Named_5Arity_FirstCase"), Benchmark]
    public int Named_NativeSwitch_5Arity_First() => SwitchNamed(_namedFirst);

    [BenchmarkCategory("Named_5Arity_LastCase"), Benchmark(Baseline = true)]
    public int Named_Match_5Arity_Last() => MatchNamed(_namedLast);

    [BenchmarkCategory("Named_5Arity_LastCase"), Benchmark]
    public int Named_NativeSwitch_5Arity_Last() => SwitchNamed(_namedLast);

    private static int MatchNamed(NamedFiveUnion union)
        => union.Match(
            static i => i,
            static s => s.Length,
            static b => b ? 1 : 0,
            static d => (int)d,
            static l => (int)l);

    private static int SwitchNamed(NamedFiveUnion union)
        => union switch
        {
            int i => i,
            string s => s.Length,
            bool b => b ? 1 : 0,
            double d => (int)d,
            long l => (int)l,
        };

    private static int Match20(in Unio<int, long, short, byte, sbyte, ushort, uint, ulong, float, double, decimal, char, bool, string, Guid, DateTime, TimeSpan, DateTimeOffset, Half, Int128> union)
        => union.Match(
            static v => v,
            static v => (int)v,
            static v => v,
            static v => v,
            static v => v,
            static v => v,
            static v => (int)v,
            static v => (int)v,
            static v => (int)v,
            static v => (int)v,
            static v => (int)v,
            static v => v,
            static v => v ? 1 : 0,
            static v => v.Length,
            static v => v.GetHashCode(),
            static v => v.Day,
            static v => v.Seconds,
            static v => v.Day,
            static v => (int)v,
            static v => (int)v);

    private static int Switch20(in Unio<int, long, short, byte, sbyte, ushort, uint, ulong, float, double, decimal, char, bool, string, Guid, DateTime, TimeSpan, DateTimeOffset, Half, Int128> union)
        => union switch
        {
            int v => v,
            long v => (int)v,
            short v => v,
            byte v => v,
            sbyte v => v,
            ushort v => v,
            uint v => (int)v,
            ulong v => (int)v,
            float v => (int)v,
            double v => (int)v,
            decimal v => (int)v,
            char v => v,
            bool v => v ? 1 : 0,
            string v => v.Length,
            Guid v => v.GetHashCode(),
            DateTime v => v.Day,
            TimeSpan v => v.Seconds,
            DateTimeOffset v => v.Day,
            Half v => (int)v,
            Int128 v => (int)v,
        };
}
#endif
