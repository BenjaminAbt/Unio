// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Unio.OpenTelemetry;

/// <summary>Opt-in activities and counters for two-case operations that treat T1 as failure.</summary>
public static class UnionTelemetry
{
    /// <summary>Register this name with the tracing and metrics providers.</summary>
    public const string SourceName = "Unio.Pipelines";

    private static readonly ActivitySource s_source = new(SourceName);
    private static readonly Meter s_meter = new(SourceName);
    private static readonly Counter<long> s_calls = s_meter.CreateCounter<long>("unio.pipeline.calls", "{call}");

    /// <summary>Runs a pipeline step. Records bounded outcome labels and never records payload or exception text.</summary>
    public static ValueTask<Unio<T, E>> TraceAsync<T, E>(Func<CancellationToken, ValueTask<Unio<T, E>>> operation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);
        cancellationToken.ThrowIfCancellationRequested();
        return ObserveAsync(operation, cancellationToken);
    }

    private static async ValueTask<Unio<T, E>> ObserveAsync<T, E>(
        Func<CancellationToken, ValueTask<Unio<T, E>>> operation, CancellationToken token)
    {
        // Keep callback exceptions and cancellation on the returned ValueTask in both modes.
        if (!s_source.HasListeners() && !s_calls.Enabled)
            return await operation(token).ConfigureAwait(false);

        using Activity? span = s_source.StartActivity("unio.pipeline");
        string outcome = "exception";
        try
        {
            var result = await operation(token).ConfigureAwait(false);
            outcome = result.IsT0 ? "success" : "failure";
            return result;
        }
        catch (OperationCanceledException)
        {
            outcome = "cancelled";
            throw;
        }
        finally
        {
            if (span is not null)
            {
                span.SetTag("unio.outcome", outcome);
                if (outcome is "failure" or "exception") span.SetStatus(ActivityStatusCode.Error);
            }
            s_calls.Add(1, new KeyValuePair<string, object?>("unio.outcome", outcome));
        }
    }
}
