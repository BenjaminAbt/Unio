// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

using System.Diagnostics;
using System.Diagnostics.Metrics;
using Xunit;
using Outcome = Unio.Unio<int, string>;

namespace Unio.OpenTelemetry.UnitTests;

public class IntegrationTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CallbackFailuresAlwaysSurfaceThroughTheValueTask(bool observe)
    {
        using ActivityListener listener = new()
        {
            ShouldListenTo = static source => source.Name == UnionTelemetry.SourceName,
            Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData
        };
        if (observe) ActivitySource.AddActivityListener(listener);
        var token = TestContext.Current.CancellationToken;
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
            if (instrument.Meter.Name is UnionTelemetry.SourceName) listener.EnableMeasurementEvents(instrument);
        };
        meter.SetMeasurementEventCallback<long>((_, n, tags, _) =>
        {
            Assert.Equal(1, n);
            Assert.Equal(1, tags.Length);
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
