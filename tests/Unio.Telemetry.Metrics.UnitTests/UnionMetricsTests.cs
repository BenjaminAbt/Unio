// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

using System.Diagnostics.Metrics;
using System.Threading.Tasks.Sources;
using Xunit;
using Result = Unio.Unio<string?, string?>;

namespace Unio.Telemetry.Metrics.UnitTests;

public class UnionMetricsTests
{
    private sealed class PendingOperation : IValueTaskSource<Result>
    {
        private ManualResetValueTaskSourceCore<Result> _source;
        public bool CapturesContext { get; private set; }

        public ValueTask<Result> Start(CancellationToken token) => new(this, _source.Version);
        public void Complete(Result result) => _source.SetResult(result);
        public Result GetResult(short token) => _source.GetResult(token);
        public ValueTaskSourceStatus GetStatus(short token) => _source.GetStatus(token);

        public void OnCompleted(Action<object?> continuation, object? state, short token, ValueTaskSourceOnCompletedFlags flags)
        {
            CapturesContext = flags.HasFlag(ValueTaskSourceOnCompletedFlags.UseSchedulingContext);
            _source.OnCompleted(continuation, state, token, flags);
        }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task RecordsOnlyRequestedInstrumentsAndPreservesResults(bool count, bool time)
    {
        List<string> counts = [];
        List<string> durations = [];
        using MeterListener listener = new();
        listener.InstrumentPublished = (instrument, meterListener) =>
        {
            if (instrument.Meter.Name is not "Unio.Metrics") return;
            if (instrument.Name is "unio.operations" && count)
            {
                Assert.Equal("{operation}", instrument.Unit);
                meterListener.EnableMeasurementEvents(instrument);
            }
            if (instrument.Name is "unio.operation.duration" && time)
            {
                Assert.Equal("s", instrument.Unit);
                meterListener.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<long>((_, value, tags, _) =>
        {
            Assert.Equal(1, value);
            counts.Add(Label(tags));
        });
        listener.SetMeasurementEventCallback<double>((_, value, tags, _) =>
        {
            Assert.True(double.IsFinite(value) && value >= 0);
            if (durations.Count == 0) Assert.True(value > 0);
            durations.Add(Label(tags));
        });
        listener.Start();

        var token = TestContext.Current.CancellationToken;
        Assert.Throws<ArgumentNullException>("operation", () => { _ = UnionMetrics.MeasureAsync<int, int>(null!, token); });
        Assert.Throws<OperationCanceledException>(() =>
        {
            _ = UnionMetrics.MeasureAsync<string?, string?>(static _ => throw new InvalidOperationException(), new CancellationToken(true));
        });

        var success = Result.FromT0(null);
        var failure = Result.FromT1("private");
        Assert.Equal(success, UnionMetrics.Record(success));
        Assert.Equal(failure, UnionMetrics.Record(failure));
        var operation = new PendingOperation();
        var pending = UnionMetrics.MeasureAsync<string?, string?>(ct =>
        {
            Assert.Equal(token, ct);
            return operation.Start(ct);
        }, token);
        Assert.False(pending.IsCompleted);
        Assert.False(operation.CapturesContext);
        Assert.Empty(durations);
        operation.Complete(success);
        Assert.Equal(success, await pending);
        Assert.Equal(failure, await UnionMetrics.MeasureAsync(_ => ValueTask.FromResult(failure), token));

        var error = new FormatException("private");
        var thrown = UnionMetrics.MeasureAsync<int, int>(_ => throw error, token);
        Assert.Same(error, await Assert.ThrowsAsync<FormatException>(thrown.AsTask));
        var cancelled = UnionMetrics.MeasureAsync<int, int>(static _ => throw new OperationCanceledException(), token);
        Assert.True(cancelled.IsCanceled);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(cancelled.AsTask);

        string[] outcomes = ["success", "failure", "exception", "cancelled"];
        Assert.Equal<string>(count ? ["success", "failure", .. outcomes] : [], counts, StringComparer.Ordinal);
        Assert.Equal<string>(time ? outcomes : [], durations, StringComparer.Ordinal);
    }

    private static string Label(ReadOnlySpan<KeyValuePair<string, object?>> tags)
    {
        Assert.Equal(1, tags.Length);
        Assert.Equal("unio.outcome", tags[0].Key);
        return Assert.IsType<string>(tags[0].Value);
    }
}
