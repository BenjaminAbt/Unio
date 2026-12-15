// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Unio.Telemetry.Metrics;

/// <summary>Records two-case outcomes through the built-in .NET metrics API.</summary>
public static class UnionMetrics
{
    /// <summary>The meter to subscribe to in a listener or exporter.</summary>
    public const string MeterName = "Unio.Metrics";

    private static readonly Meter s_meter = new(MeterName);
    private static readonly Counter<long> s_operations = s_meter.CreateCounter<long>("unio.operations", "{operation}");
    private static readonly Histogram<double> s_duration = s_meter.CreateHistogram<double>("unio.operation.duration", "s");

    /// <summary>Counts an existing result and returns it unchanged. Slot zero is success.</summary>
    public static Unio<T, E> Record<T, E>(Unio<T, E> result)
    {
        s_operations.Add(1, Outcome(result));
        return result;
    }

    /// <summary>Counts and times one operation. Callback exceptions and cancellation propagate to the caller.</summary>
    public static ValueTask<Unio<T, E>> MeasureAsync<T, E>(
        Func<CancellationToken, ValueTask<Unio<T, E>>> operation, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);
        cancellationToken.ThrowIfCancellationRequested();
        return ObserveAsync(operation, cancellationToken);
    }

    private static KeyValuePair<string, object?> Outcome<T, E>(Unio<T, E> result)
        => new("unio.outcome", result.IsT0 ? "success" : "failure");

    private static async ValueTask<Unio<T, E>> ObserveAsync<T, E>(
        Func<CancellationToken, ValueTask<Unio<T, E>>> operation, CancellationToken token)
    {
        if (!s_operations.Enabled && !s_duration.Enabled)
            return await operation(token).ConfigureAwait(false);

        long start = Stopwatch.GetTimestamp();
        KeyValuePair<string, object?> outcome = new("unio.outcome", "exception");
        try
        {
            var result = await operation(token).ConfigureAwait(false);
            outcome = Outcome(result);
            return result;
        }
        catch (OperationCanceledException)
        {
            outcome = new("unio.outcome", "cancelled");
            throw;
        }
        finally
        {
            double seconds = Stopwatch.GetElapsedTime(start).TotalSeconds;
            s_operations.Add(1, outcome);
            s_duration.Record(seconds, outcome);
        }
    }
}
