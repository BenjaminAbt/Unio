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
    public async Task CancellationPreventsCallbacksAndEnumeration()
    {
        var cancelled = new CancellationToken(true);
        var token = TestContext.Current.CancellationToken;
        static async IAsyncEnumerable<Result> Empty()
        {
            await Task.Yield();
            yield break;
        }
        await Assert.ThrowsAsync<OperationCanceledException>(() => s_ok.FlatMapT0Async(Next, token).TapT0Async(static (_, _) => default, cancelled).AsTask());
        await Assert.ThrowsAsync<OperationCanceledException>(() => s_ok.RecoverAsync(static (_, _) => default, cancelled).AsTask());
        await Assert.ThrowsAsync<OperationCanceledException>(() => s_ok.EnsureAsync(static (_, _) => new(true), static _ => "bad", cancelled).AsTask());
        await Assert.ThrowsAsync<OperationCanceledException>(() => s_ok.ZipAsync(static _ => new ValueTask<Result>(s_ok), cancelled).AsTask());
        await Assert.ThrowsAsync<OperationCanceledException>(() => TryAsync<int, string, Exception>(static _ => new(1), static _ => "bad", cancelled).AsTask());
        await Assert.ThrowsAsync<OperationCanceledException>(() => Empty().SequenceAsync(cancelled).AsTask());
        await Assert.ThrowsAsync<OperationCanceledException>(() => Empty().PartitionAsync(cancelled).AsTask());
        await Assert.ThrowsAsync<ArgumentNullException>("source", () => AsyncPipelineExtensions.SequenceAsync<int, string>(null!, token).AsTask());
        await Assert.ThrowsAsync<ArgumentNullException>("step", () => Empty().TraverseAsync<Result, int, string>(null!, token).AsTask());
        await Assert.ThrowsAsync<ArgumentNullException>("source", () => AsyncPipelineExtensions.PartitionAsync<int, string>(null!, token).AsTask());

        using var cts = new CancellationTokenSource();
        async IAsyncEnumerable<Result> CancelDuringRead()
        {
            await cts.CancelAsync().ConfigureAwait(false);
            yield return s_ok;
        }
        await Assert.ThrowsAsync<OperationCanceledException>(() => CancelDuringRead().SequenceAsync(cts.Token).AsTask());
        using var other = new CancellationTokenSource();
        async IAsyncEnumerable<Result> CancelPartition()
        {
            await other.CancelAsync().ConfigureAwait(false);
            yield return s_ok;
        }
        await Assert.ThrowsAsync<OperationCanceledException>(() => CancelPartition().PartitionAsync(other.Token).AsTask());
    }

    [Fact]
    public async Task SuspendedCallbacksDoNotPostToTheCallingContext()
    {
        var token = TestContext.Current.CancellationToken;
        var gate = new TaskCompletionSource<Result>(TaskCreationOptions.RunContinuationsAsynchronously);
        var predicate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var number = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        static async IAsyncEnumerable<Result> Stream(Task<Result> item)
        {
            yield return await item.ConfigureAwait(false);
        }
        var probe = new PostCounter();
        var previous = SynchronizationContext.Current;
        Task[] pending;
        try
        {
            SynchronizationContext.SetSynchronizationContext(probe);
            ValueTask<Result> Wait(int _, CancellationToken ct) => new(gate.Task);
            pending = [
                new ValueTask<Result>(gate.Task).FlatMapT0Async(Next, token).AsTask(),
                new ValueTask<Result>(s_ok).FlatMapT0Async(Wait, token).AsTask(),
                new ValueTask<Result>(gate.Task).TapT0Async(static (_, _) => default, token).AsTask(),
                new ValueTask<Result>(s_ok).TapT0Async((_, _) => new(gate.Task), token).AsTask(),
                s_ok.EnsureAsync((_, _) => new(predicate.Task), static _ => "bad", token).AsTask(),
                s_ok.ZipAsync(_ => new ValueTask<Result>(gate.Task), token).AsTask(),
                Stream(gate.Task).SequenceAsync(token).AsTask(),
                Stream(gate.Task).PartitionAsync(token).AsTask(),
                Stream(Task.FromResult(s_ok)).TraverseAsync((_, _) => new ValueTask<Result>(gate.Task), token).AsTask(),
                TryAsync<int, string, Exception>(_ => new(number.Task), static e => e.Message, token).AsTask()
            ];
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
        gate.SetResult(s_ok);
        predicate.SetResult(true);
        number.SetResult(1);
        await Task.WhenAll(pending);
        Assert.Equal(0, probe.Posts);
    }

    private sealed class PostCounter : SynchronizationContext
    {
        private int _posts;
        public int Posts => _posts;
        public override void Post(SendOrPostCallback d, object? state)
        {
            Interlocked.Increment(ref _posts);
            base.Post(d, state);
        }
    }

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
        var exception = Assert.Throws<ArgumentException>("destination", () => AsyncPipelineExtensions.CopyT0To<int, string>([s_ok], []));
        Assert.StartsWith("Insufficient space.", exception.Message, StringComparison.Ordinal);
        Assert.Equal(1, Assert.IsType<List<int>>(values[..1].SequenceSpan().AsT0).Capacity);
    }
}
