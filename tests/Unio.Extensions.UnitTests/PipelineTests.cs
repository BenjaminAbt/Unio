// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

namespace Unio.Extensions.UnitTests;

public class PipelineTests
{
    private static readonly Unio<int, string> Ok = 42;
    private static readonly Unio<int, string> Failure = "error";

    [Fact]
    public void CompositionUsesActiveCaseOnly()
    {
        static Unio<long, string> Step(int i) => i > 0 ? (long)i : "negative";
        static Unio<int, bool> Retry(string message) => message.Length;
        Assert.Equal(42L, Ok.FlatMapT0(Step).AsT0);
        Assert.Equal("negative", ((Unio<int, string>)(-1)).FlatMapT0(Step).AsT1);
        Assert.Equal("error", Failure.FlatMapT0(Step).AsT1);
        Assert.Equal(42, Ok.FlatMapT1(Retry).AsT0);
        Assert.Equal(5, Failure.FlatMapT1(Retry).AsT0);
        Assert.Equal(Ok, new Unio<Unio<int, string>, string>(Ok).Flatten());
        Assert.Equal(Failure, new Unio<Unio<int, string>, string>("error").Flatten());
        Assert.Equal(43, Ok.MapAll(static i => i + 1, static s => s.Length).AsT0);
        Assert.Equal(42, Ok.MatchOr(static () => -1, whenT0: static i => i));
        Assert.Equal(5, Failure.MatchOr(static () => -1, whenT1: static s => s.Length));
        Assert.Equal(-1, Ok.MatchOr(static () => -1));
        Assert.Equal(-1, Failure.MatchOr(static () => -1));
        Assert.Equal(Ok, Ok.WhereT0(static i => i > 0, "error"));
        Assert.Equal(Failure, Ok.WhereT0(static i => i < 0, "error"));
        Assert.Equal(Failure, Failure.WhereT0(static _ => throw new InvalidOperationException(), "wrong"));
        Assert.Equal(42, Ok.GetT0OrThrow(static s => new FormatException(s)));
        Assert.Throws<FormatException>(() => Failure.GetT0OrThrow(static s => new FormatException(s)));
        Assert.Equal((42, 42), Ok.Zip(Ok).AsT0);
        Assert.Equal("error", Failure.Zip((Unio<int, string>)"second").AsT1);
        Assert.Equal("error", Ok.Zip(Failure).AsT1);
    }

    [Fact]
    public void CollectionsPreserveOrderAndShortCircuit()
    {
        Unio<int, string>[] values = [Ok, Failure, 7, "last"];
        Assert.Equal("error", values.Sequence().AsT1);
        Assert.Empty(Array.Empty<Unio<int, string>>().Sequence().AsT0);
        Assert.Equal([42, 7], values.OfT0());
        var (left, right) = values.Partition();
        Assert.Equal([42, 7], left);
        Assert.Equal(["error", "last"], right);
        static Unio<int, string> Step(int i) => i switch
        {
            1 => 2,
            2 => "stop",
            _ => throw new InvalidOperationException()
        };
        Assert.Equal("stop", new[] { 1, 2, 3 }.Traverse(Step).AsT1);
        Assert.Equal([2], new[] { 1 }.Traverse(Step).AsT0);
    }

    [Fact]
    public async Task ValueTasksHandleCompletionSuspensionAndSkippedBranches()
    {
        Assert.Equal(43, (await Ok.BindT0ValueAsync(static i => new ValueTask<int>(i + 1))).AsT0);
        Assert.Equal(Failure, await Failure.BindT0ValueAsync(static i => new ValueTask<int>(i)));
        Assert.Equal(Ok, await Ok.BindT1ValueAsync(static s => new ValueTask<string>(s)));
        Assert.Equal(5, (await Failure.BindT1ValueAsync(static async s => { await Task.Yield(); return s.Length; })).AsT1);
        int count = 0;
        ValueTask Add(int i) { count += i; return ValueTask.CompletedTask; }
        ValueTask Error(string s) => Add(s.Length);
        Assert.Equal(Ok, await Ok.TapT0ValueAsync(Add));
        Assert.Equal(Ok, await Ok.TapT1ValueAsync(Error));
        Assert.Equal(Failure, await Failure.TapT0ValueAsync(Add));
        Assert.Equal(Failure, await Failure.TapT1ValueAsync(Error));
        await Ok.SwitchValueAsync(Add, Error);
        await Failure.SwitchValueAsync(Add, Error);
        Assert.Equal(94, count);
        Assert.Equal(5, await Failure.FoldValueAsync(static i => new ValueTask<int>(i), static s => new ValueTask<int>(s.Length)));
        await Assert.ThrowsAsync<FormatException>(() => Ok.TapT0ValueAsync(static _ => ValueTask.FromException(new FormatException())).AsTask());
    }
}
