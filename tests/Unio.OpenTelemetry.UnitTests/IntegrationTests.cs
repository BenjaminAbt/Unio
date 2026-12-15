// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

using System.Diagnostics;
using System.Diagnostics.Metrics;
using Xunit;
using Outcome = Unio.Unio<int, string>;

namespace Unio.OpenTelemetry.UnitTests;

public class IntegrationTests
{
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
