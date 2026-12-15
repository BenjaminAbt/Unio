// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

using Xunit;
using static Unio.Extensions.AsyncPipelineExtensions;
using Result = Unio.Unio<int, string>;

namespace Unio.Extensions.UnitTests;

public class AsyncPipelineTests
{
    private static readonly Result s_ok = 2;
    private static readonly Result s_error = "bad";
    private static ValueTask<Result> Next(int input, CancellationToken token) => new((Result)(input + 1));

    [Fact]
    public async Task Compose()
    {
        int seen = 0;
        var token = TestContext.Current.CancellationToken;
        var result = await s_ok.FlatMapT0Async(Next, token).FlatMapT0Async(Next, token)
            .TapT0Async((n, ct) => { Assert.Equal(token, ct); seen = n; return default; }, token);
        Assert.Equal(4, seen);
        Assert.Equal(4, result.AsT0);
        Assert.Equal(s_error, await s_error.FlatMapT0Async(Next, token).TapT0Async(static (_, _) => throw new Exception(), token));
        Assert.Equal(s_ok, s_ok.Recover(static _ => throw new Exception()));
        Assert.Equal(s_ok, s_error.Recover(static _ => s_ok));
        Assert.Equal(s_ok, await s_ok.RecoverAsync(static (_, _) => throw new Exception(), token));
        Assert.Equal(s_ok, await s_error.RecoverAsync(static (_, _) => new(s_ok), token));
        foreach (var item in new Result[] { s_ok, s_error, -1 })
        {
            Result expected = item == s_ok ? s_ok : s_error;
            Assert.Equal(expected, item.Ensure(static n => n > 0, static _ => "bad"));
            Assert.Equal(expected, await item.EnsureAsync(static (n, _) => new(n > 0), static _ => "bad", token));
        }
        Assert.Equal((2, 2), (await s_ok.ZipAsync(static _ => ValueTask.FromResult(s_ok), token)).AsT0);
        Assert.Equal("bad", (await s_error.ZipAsync(static _ => ValueTask.FromResult(s_ok), token)).AsT1);
        await Assert.ThrowsAsync<OperationCanceledException>(async () => await s_ok.FlatMapT0Async(Next, new CancellationToken(true)).ConfigureAwait(true));
    }

    [Fact]
    public async Task ExplicitFailures()
    {
        var token = TestContext.Current.CancellationToken;
        Assert.Equal(s_ok, Try<int, string, Exception>(static () => 2, static e => e.Message));
        Assert.Equal(s_error, Try<int, string, Exception>(static () => throw new FormatException("bad"), static e => e.Message));
        Assert.Throws<FormatException>(() => Try<int, string, ArgumentException>(static () => throw new FormatException(), static e => e.Message));
        Assert.Throws<OperationCanceledException>(() => Try<int, string, Exception>(static () => throw new OperationCanceledException(), static e => e.Message));
        Assert.Equal(s_ok, await TryAsync<int, string, Exception>(static _ => new(2), static e => e.Message, token).ConfigureAwait(true));
        Assert.Equal(s_error, await TryAsync<int, string, Exception>(static _ => throw new FormatException("bad"), static e => e.Message, token).ConfigureAwait(true));
        await Assert.ThrowsAsync<FormatException>(async () => await TryAsync<int, string, ArgumentException>(
            static _ => throw new FormatException(), static e => e.Message, token).ConfigureAwait(true));
        await Assert.ThrowsAsync<OperationCanceledException>(async () => await TryAsync<int, string, Exception>(
            static _ => throw new OperationCanceledException(), static e => e.Message, token).ConfigureAwait(true));
    }

    [Fact]
    public async Task Streams()
    {
        var token = TestContext.Current.CancellationToken;
        int visits = 0;
        async IAsyncEnumerable<Result> Values(bool errors)
        {
            await Task.Yield();
            visits++;
            yield return s_ok;
            if (errors)
            {
                visits++;
                yield return s_error;
                visits++;
                yield return s_ok;
            }
        }

        Assert.Equal("bad", (await Values(true).SequenceAsync(token)).AsT1);
        Assert.Equal(2, visits);
        Assert.Equal(2, Assert.Single((await Values(false).SequenceAsync(token)).AsT0));
        var (left, right) = await Values(true).PartitionAsync(token);
        Assert.Equal(new[] { 2, 2 }, left);
        Assert.Equal("bad", Assert.Single(right));
    }

    [Fact]
    public void SmallBatchesReserveOnlyTheirKnownSize()
    {
        IEnumerable<Result> items = new[] { s_ok, s_ok, s_ok };
        var results = Assert.IsType<List<int>>(items.Sequence().AsT0);
        Assert.Equal(3, results.Capacity);
        Assert.Equal(3, results.Count);
        Assert.Throws<ArgumentNullException>("source", () => UnioPipelineExtensions.Sequence<int, string>(null!));
    }

    [Fact]
    public void Spans()
    {
        ReadOnlySpan<Result> values = new Result[] { s_ok, s_error };
        Span<int> buffer = stackalloc int[1];
        Assert.Equal(1, values.CopyT0To(buffer));
        Assert.Equal(2, Assert.Single(new[] { s_ok }.Where(static _ => true).Sequence().AsT0));
        Assert.Equal(2, buffer[0]);
        Assert.Equal("bad", values.SequenceSpan().AsT1);
        Assert.Equal(2, Assert.Single(values[..1].SequenceSpan().AsT0));
        Assert.Throws<ArgumentException>(() => AsyncPipelineExtensions.CopyT0To<int, string>([s_ok], []));
    }
}
