// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

using System.Threading.Tasks.Sources;

namespace Unio.Extensions.UnitTests;

public class PipelineContractTests
{
    [Fact]
    public void NullArgumentsReportTheOffendingParameter()
    {
        IEnumerable<Unio<int, string>> missing = null!;
        Assert.Throws<ArgumentNullException>("source", () => missing.Sequence());
        Assert.Throws<ArgumentNullException>("step", () => Array.Empty<int>().Traverse<int, int, string>(null!));
        Assert.Throws<ArgumentNullException>("values", () => missing.Partition());
        Assert.Throws<ArgumentNullException>("values", () => missing.OfT0().ToArray());
    }

    [Fact]
    public async Task SuspendedStepsAvoidSchedulingContextCapture()
    {
        Unio<int, string> left = 1;
        Unio<int, string> right = "a";
        var first = new Probe();
        var second = new Probe();
        var third = new Probe();
        var a = left.BindT0ValueAsync(_ => new ValueTask<int>(first, 0));
        var b = right.BindT1ValueAsync(_ => new ValueTask<int>(second, 0));
        var c = left.TapT0ValueAsync(_ => new ValueTask(third, 0));
        foreach (var probe in new[] { first, second, third })
        {
            Assert.False(probe.CaptureContext);
            probe.Complete();
        }

        Assert.Equal(42, (await a).AsT0);
        Assert.Equal(42, (await b).AsT1);
        Assert.Equal(left, await c);
    }

    [Fact]
    public async Task TaskOperatorsAvoidCapturingCallerContext()
    {
        Unio<int, string> left = 1;
        Unio<int, string> right = "a";
        var probe = new SchedulingProbe();
        var gate = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        Task[] pending;
        var previous = SynchronizationContext.Current;
        try
        {
            SynchronizationContext.SetSynchronizationContext(probe);
            pending = [left.BindT0Async(_ => gate.Task), right.BindT1Async(_ => gate.Task),
                left.TapT0Async(_ => gate.Task), right.TapT1Async(_ => gate.Task)];
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
        gate.SetResult(42);
        await Task.WhenAll(pending);
        Assert.Equal(0, probe.Posts);
    }

    private sealed class SchedulingProbe : SynchronizationContext
    {
        private int _posts;
        public int Posts => _posts;

        public override void Post(SendOrPostCallback d, object? state)
        {
            Interlocked.Increment(ref _posts);
            base.Post(d, state);
        }
    }

    private sealed class Probe : IValueTaskSource<int>, IValueTaskSource
    {
        private ManualResetValueTaskSourceCore<int> _source;
        public bool CaptureContext { get; private set; }

        public void Complete() => _source.SetResult(42);
        public int GetResult(short token) => _source.GetResult(token);
        void IValueTaskSource.GetResult(short token) => _source.GetResult(token);
        public ValueTaskSourceStatus GetStatus(short token) => _source.GetStatus(token);

        public void OnCompleted(Action<object?> continuation, object? state, short token, ValueTaskSourceOnCompletedFlags flags)
        {
            CaptureContext = flags.HasFlag(ValueTaskSourceOnCompletedFlags.UseSchedulingContext);
            _source.OnCompleted(continuation, state, token, flags);
        }
    }
}
