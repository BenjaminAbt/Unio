// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Threading.Tasks.Sources;
using Xunit;
using Outcome = Unio.Unio<int, string>;

namespace Unio.OpenTelemetry.UnitTests;

public class IntegrationTests
{
    private sealed class SuspendedOperation : IValueTaskSource<Outcome>
    {
        private ManualResetValueTaskSourceCore<Outcome> _source;
        public bool CapturesContext { get; private set; }

        public ValueTask<Outcome> Start(CancellationToken token) => new(this, _source.Version);
        public void Complete() => _source.SetResult(42);
        public Outcome GetResult(short token) => _source.GetResult(token);
        public ValueTaskSourceStatus GetStatus(short token) => _source.GetStatus(token);

        public void OnCompleted(Action<object?> continuation, object? state, short token, ValueTaskSourceOnCompletedFlags flags)
        {
            CapturesContext = flags.HasFlag(ValueTaskSourceOnCompletedFlags.UseSchedulingContext);
            _source.OnCompleted(continuation, state, token, flags);
        }
    }

    [Fact]
    public async Task ValidatesArgumentsBeforeCallingTheOperation()
    {
        await Assert.ThrowsAsync<ArgumentNullException>("operation", () =>
            UnionTelemetry.TraceAsync<int, string>(null!, TestContext.Current.CancellationToken).AsTask());
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            UnionTelemetry.TraceAsync<int, string>(static _ => new((Outcome)1), new CancellationToken(true)).AsTask());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CallbackFailuresAlwaysSurfaceThroughTheValueTask(bool observe)
    {
        using ActivityListener listener = new()
        {
            ShouldListenTo = static source => source.Name is UnionTelemetry.SourceName,
            Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData
        };
        if (observe) ActivitySource.AddActivityListener(listener);
        var parent = Activity.Current;
        var success = await UnionTelemetry.TraceAsync<int, string>(_ =>
        {
            if (observe) Assert.Equal("unio.pipeline", Activity.Current?.OperationName);
            else Assert.Same(parent, Activity.Current);
            return new((Outcome)1);
        }, TestContext.Current.CancellationToken);
        Assert.Equal(1, success.AsT0);
        var token = TestContext.Current.CancellationToken;
        var operation = new SuspendedOperation();
        var pending = UnionTelemetry.TraceAsync(operation.Start, token);
        Assert.False(operation.CapturesContext);
        operation.Complete();
        Assert.Equal(42, (await pending).AsT0);
        var error = new InvalidOperationException();
        var thrown = UnionTelemetry.TraceAsync<int, string>(_ => throw error, token);
        var faulted = UnionTelemetry.TraceAsync<int, string>(_ => ValueTask.FromException<Outcome>(error), token);
        var cancelled = UnionTelemetry.TraceAsync<int, string>(static _ => throw new OperationCanceledException(), token);
        Assert.Same(error, await Assert.ThrowsAsync<InvalidOperationException>(thrown.AsTask));
        Assert.Same(error, await Assert.ThrowsAsync<InvalidOperationException>(faulted.AsTask));
        Assert.True(cancelled.IsCanceled);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(cancelled.AsTask);
    }

    [Fact]
    public async Task RecordsOnlyBoundedOutcomes()
    {
        var token = TestContext.Current.CancellationToken;
        static ValueTask<Outcome> Success(CancellationToken _) => new((Outcome)7);
        Assert.Equal(7, (await UnionTelemetry.TraceAsync(Success, token)).AsT0);
        List<string> labels = [];
        using MeterListener meter = new();
        meter.InstrumentPublished = (instrument, listener) =>
        {
            if (instrument.Meter.Name is UnionTelemetry.SourceName)
            {
                Assert.Equal("unio.pipeline.calls", instrument.Name);
                Assert.Equal("{call}", instrument.Unit);
                listener.EnableMeasurementEvents(instrument);
            }
        };
        meter.SetMeasurementEventCallback<long>((_, n, tags, _) =>
        {
            Assert.Equal(1, n);
            Assert.Equal(1, tags.Length);
            Assert.Equal("unio.outcome", tags[0].Key);
            labels.Add((string)tags[0].Value!);
        });
        meter.Start();
        await UnionTelemetry.TraceAsync(Success, token);
        List<Activity> spans = [];
        using ActivityListener listener = new()
        {
            ShouldListenTo = static source => source.Name is UnionTelemetry.SourceName,
            Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStopped = spans.Add
        };
        ActivitySource.AddActivityListener(listener);
        await UnionTelemetry.TraceAsync(Success, token);
        await UnionTelemetry.TraceAsync<int, string>(static _ => new((Outcome)"private"), token);
        await Assert.ThrowsAsync<InvalidOperationException>(() => UnionTelemetry.TraceAsync<int, string>(
            static _ => ValueTask.FromException<Outcome>(new InvalidOperationException("private")), token).AsTask());
        await Assert.ThrowsAsync<OperationCanceledException>(() => UnionTelemetry.TraceAsync<int, string>(
            static _ => throw new OperationCanceledException(), token).AsTask());
        Assert.Equal(new[] { "success", "success", "failure", "exception", "cancelled" }, labels, StringComparer.Ordinal);
        Assert.Equal(4, spans.Count);
        Assert.Equal(ActivityStatusCode.Error, spans[1].Status);
        Assert.Equal(ActivityStatusCode.Error, spans[2].Status);
        Assert.All(spans, static activity => Assert.Equal("unio.outcome", Assert.Single(activity.TagObjects).Key));
    }
}
