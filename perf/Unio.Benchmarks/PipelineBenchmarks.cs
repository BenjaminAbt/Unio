// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;
using Microsoft.AspNetCore.Http;
using Unio.AspNetCore.MinimalApi;
using Unio.Extensions;
using Unio.Types;
using Wide = Unio.Unio<decimal, System.Guid, System.DateTimeOffset, System.Int128, System.UInt128, long, int, string>;

namespace Unio.Benchmarks;

[MemoryDiagnoser]
[ShortRunJob]
public class PipelineBenchmarks
{
    private readonly Unio<int, NotFound> _missing = new NotFound();
    private readonly Unio<int, NotFound> _ok = 42;
    private readonly Unio<int, string> _failed = "error";
    private readonly Unio<int, string> _number = 42;
    private readonly Unio<int, string> _text = "hello";
    private readonly Wide _wide = 42;
    private readonly Unio<int, string>[] _random = CreateRandom();
    private int _index;

    private static Unio<int, string>[] CreateRandom()
    {
        Random random = new(7);
        return Enumerable.Range(0, 1024).Select(i => random.Next(2) == 1 ? (Unio<int, string>)i : "error").ToArray();
    }

    [Benchmark] public IResult Marker() => _missing.ToHttpResult();
    [Benchmark] public IResult MarkerBoxed() => LegacyMap(_missing.Value);

    // Keep the original runtime-type dispatch for a comparable baseline.
    private static IResult LegacyMap(object? value) => value switch
    {
        BadRequest => Results.BadRequest(),
        Unauthorized => Results.StatusCode(401),
        Forbidden => Results.StatusCode(403),
        NotFound => Results.NotFound(),
        Conflict => Results.Conflict(),
        Created => Results.StatusCode(201),
        Accepted => Results.Accepted(),
        NoContent => Results.NoContent(),
        _ => Results.Ok(value)
    };

    [Benchmark] public IResult Payload() => _ok.ToHttpResult();
    [Benchmark] public IResult ExtendedError() => _missing.ToMappedHttpResult();
    [Benchmark] public Task<Unio<int, string>> TaskSkipped() => _failed.TapT0Async(static _ => Task.CompletedTask);
    [Benchmark] public ValueTask<Unio<int, string>> ValueTaskSkipped() => _failed.TapT0ValueAsync(static _ => ValueTask.CompletedTask);
    [Benchmark] public ValueTask<Unio<int, string>> ValueTaskCompleted() => _number.TapT0ValueAsync(static _ => ValueTask.CompletedTask);
    [Benchmark] public Task<Unio<int, string>> TaskCompleted() => _number.TapT0Async(static _ => Task.CompletedTask);
    [Benchmark] public Task<Unio<int, string>> TaskSuspended() => _number.TapT0Async(static async _ => await Task.Yield());
    [Benchmark] public ValueTask<Unio<int, string>> ValueTaskSuspended() => _number.TapT0ValueAsync(static async _ => await Task.Yield());
    [Benchmark] public ValueTask<Unio<int, string>> BindCompleted() => _number.BindT0ValueAsync(static n => new ValueTask<int>(n + 1));
    [Benchmark] public ValueTask<Unio<int, string>> BindSuspended() => _number.BindT0ValueAsync(static async n => { await Task.Yield(); return n + 1; });
    [Benchmark] public ValueTask<int> FoldCompleted() => _number.FoldValueAsync(static n => new ValueTask<int>(n), static s => new ValueTask<int>(s.Length));
    [Benchmark] public ValueTask<int> FoldSuspended() => _number.FoldValueAsync(static async n => { await Task.Yield(); return n; }, static s => new ValueTask<int>(s.Length));
    [Benchmark] public ValueTask SwitchCompleted() => _number.SwitchValueAsync(static _ => ValueTask.CompletedTask, static _ => ValueTask.CompletedTask);
    [Benchmark] public ValueTask SwitchSuspended() => _number.SwitchValueAsync(static async _ => await Task.Yield(), static _ => ValueTask.CompletedTask);
    [Benchmark] public int Utf8() => _text.TryFormat(stackalloc byte[32], out int n, "D3", null) ? n : 0;
    [Benchmark] public int Utf16() => _number.TryFormat(stackalloc char[32], out int n, "D3", null) ? n : 0;
    [Benchmark] public int RandomMatch() => _random[_index++ & 1023].Match(static n => n, static s => s.Length);
    [Benchmark] public int ByValue() => Extract(_wide);
    [Benchmark] public int ByReference() => ExtractByRef(in _wide);
    [Benchmark] public bool Equality() => _wide.Equals(_wide);
    [Benchmark] public bool TryPick() => _wide.TryPickT0(out _, out _);
    [Benchmark] public int Map() => _wide.MapT6(static i => i + 1).AsT6;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int Extract(Wide value) => value.AsT6;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int ExtractByRef(in Wide value) => value.AsT6;

    internal void VerifyAllocations()
    {
        Verify(nameof(Marker), Marker);
        Verify(nameof(ValueTaskSkipped), ValueTaskSkipped);
        Verify(nameof(ValueTaskCompleted), ValueTaskCompleted);
        Verify(nameof(BindCompleted), BindCompleted);
        Verify(nameof(FoldCompleted), FoldCompleted);
        Verify(nameof(SwitchCompleted), SwitchCompleted);
        Verify(nameof(RandomMatch), RandomMatch);
        Verify(nameof(Utf8), Utf8);
        Verify(nameof(JsonReadBenchmarks.Reader), new JsonReadBenchmarks().Reader);
    }

    private static void Verify<T>(string name, Func<T> operation)
    {
        for (int i = 0; i < 10_000; i++) operation();
        long before = GC.GetAllocatedBytesForCurrentThread();
        T last = default!;
        for (int i = 0; i < 100_000; i++) last = operation();
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        GC.KeepAlive(last);
        Console.WriteLine($"{name}: {allocated} bytes in 100000 calls");
        if (allocated != 0) throw new InvalidOperationException($"{name} allocated {allocated} bytes.");
    }
}
