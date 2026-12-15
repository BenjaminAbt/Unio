// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

using System.Threading.Tasks.Sources;

namespace Unio.Extensions.UnitTests;

public class ValueTaskCompletionTests
{
    [Fact]
    public async Task ConsumesCompletedSourcesOnce()
    {
        Unio<int, string> left = 42;
        Unio<int, string> right = "a";
        var source = new Completed();
        var tapped = left.TapT0ValueAsync(_ => new ValueTask(source, 0));
        Assert.True(tapped.IsCompletedSuccessfully);
        Assert.Equal(left, await tapped);
        Assert.Equal(1, source.Reads);
        var bound = right.BindT1ValueAsync(static text => new ValueTask<int>(text.Length));
        Assert.True(bound.IsCompletedSuccessfully);
        Assert.Equal(1, (await bound).AsT1);
        Assert.Equal(42, await left.FoldValueAsync(static n => new(n), static s => new ValueTask<int>(s.Length)));
        await left.SwitchValueAsync(static _ => ValueTask.CompletedTask, static _ => throw new InvalidOperationException());
    }

    [Fact]
    public async Task PreservesFailuresAndAsynchronousCompletion()
    {
        Unio<int, string> left = 42;
        var error = left.BindT0ValueAsync<int, string, int>(static _ => throw new FormatException());
        var cancelled = left.TapT0ValueAsync(static _ => throw new OperationCanceledException());
        await Assert.ThrowsAsync<FormatException>(error.AsTask);
        Assert.True(cancelled.IsCanceled);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(cancelled.AsTask);
        var gate = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var pending = left.BindT0ValueAsync(_ => new ValueTask<int>(gate.Task));
        Assert.False(pending.IsCompleted);
        gate.SetResult(17);
        Assert.Equal(17, (await pending).AsT0);
    }

    private sealed class Completed : IValueTaskSource
    {
        public int Reads { get; private set; }
        public void GetResult(short token) => Reads++;
        public ValueTaskSourceStatus GetStatus(short token) => ValueTaskSourceStatus.Succeeded;
        public void OnCompleted(Action<object?> continuation, object? state, short token, ValueTaskSourceOnCompletedFlags flags)
            => throw new InvalidOperationException();
    }
}
