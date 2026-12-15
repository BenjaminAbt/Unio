// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

namespace Unio.Extensions;

/// <summary>Composable success steps. Cancellation propagates independently of domain errors.</summary>
public static class AsyncPipelineExtensions
{
    /// <summary>Runs a fallible asynchronous step for a success.</summary>
    public static ValueTask<Unio<R, E>> FlatMapT0Async<T, E, R>(this Unio<T, E> value,
        Func<T, CancellationToken, ValueTask<Unio<R, E>>> step, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return value.IsT0 ? step(value.AsT0, cancellationToken) : new(new Unio<R, E>(value.AsT1));
    }

    /// <summary>Continues an asynchronous success pipeline.</summary>
    public static async ValueTask<Unio<R, E>> FlatMapT0Async<T, E, R>(this ValueTask<Unio<T, E>> source,
        Func<T, CancellationToken, ValueTask<Unio<R, E>>> step, CancellationToken cancellationToken = default)
        => await (await source.ConfigureAwait(false)).FlatMapT0Async(step, cancellationToken).ConfigureAwait(false);

    /// <summary>Observes the successful result of the pipeline once.</summary>
    public static async ValueTask<Unio<T, E>> TapT0Async<T, E>(this ValueTask<Unio<T, E>> source,
        Func<T, CancellationToken, ValueTask> observer, CancellationToken cancellationToken = default)
    {
        var result = await source.ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        if (result.IsT0) await observer(result.AsT0, cancellationToken).ConfigureAwait(false);
        return result;
    }

    /// <summary>Replaces an error with the result of a recovery step.</summary>
    public static Unio<T, E> Recover<T, E>(this Unio<T, E> value, Func<E, Unio<T, E>> recovery)
        => value.IsT1 ? recovery(value.AsT1) : value;

    /// <summary>Replaces an error with an asynchronous recovery result.</summary>
    public static ValueTask<Unio<T, E>> RecoverAsync<T, E>(this Unio<T, E> value,
        Func<E, CancellationToken, ValueTask<Unio<T, E>>> recovery, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return value.IsT1 ? recovery(value.AsT1, cancellationToken) : new(value);
    }

    /// <summary>Evaluates the error factory only for a rejected success.</summary>
    public static Unio<T, E> Ensure<T, E>(this Unio<T, E> value, Func<T, bool> predicate, Func<T, E> error)
        => value.IsT0 && !predicate(value.AsT0) ? new Unio<T, E>(error(value.AsT0)) : value;

    /// <summary>Checks an asynchronous predicate and preserves prior errors.</summary>
    public static async ValueTask<Unio<T, E>> EnsureAsync<T, E>(this Unio<T, E> value,
        Func<T, CancellationToken, ValueTask<bool>> predicate, Func<T, E> error, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (value.IsT1 || await predicate(value.AsT0, cancellationToken).ConfigureAwait(false)) return value;
        return new Unio<T, E>(error(value.AsT0));
    }

    /// <summary>Runs the right step only after a successful left result.</summary>
    public static async ValueTask<Unio<(T Left, R Right), E>> ZipAsync<T, R, E>(this Unio<T, E> left,
        Func<CancellationToken, ValueTask<Unio<R, E>>> right, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (left.IsT1) return left.AsT1;
        return left.Zip(await right(cancellationToken).ConfigureAwait(false));
    }

    /// <summary>Converts only the selected exception type into a domain error. Cancellation propagates.</summary>
    public static Unio<T, E> Try<T, E, TException>(Func<T> operation, Func<TException, E> error) where TException : Exception
    {
        try { return operation(); }
        catch (TException exception) when (exception is not OperationCanceledException) { return error(exception); }
    }

    /// <summary>Converts only selected asynchronous failures into domain errors.</summary>
    public static async ValueTask<Unio<T, E>> TryAsync<T, E, TException>(Func<CancellationToken, ValueTask<T>> operation,
        Func<TException, E> error, CancellationToken cancellationToken = default) where TException : Exception
    {
        cancellationToken.ThrowIfCancellationRequested();
        try { return await operation(cancellationToken).ConfigureAwait(false); }
        catch (TException exception) when (exception is not OperationCanceledException) { return error(exception); }
    }

    /// <summary>Collects successes in stream order up to the first error.</summary>
    public static ValueTask<Unio<IReadOnlyList<T>, E>> SequenceAsync<T, E>(this IAsyncEnumerable<Unio<T, E>> source,
        CancellationToken cancellationToken = default)
        => source.TraverseAsync(static (value, _) => ValueTask.FromResult(value), cancellationToken);

    /// <summary>Maps sequentially with immediate disposal at the first error.</summary>
    public static async ValueTask<Unio<IReadOnlyList<R>, E>> TraverseAsync<T, R, E>(this IAsyncEnumerable<T> source,
        Func<T, CancellationToken, ValueTask<Unio<R, E>>> step, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(step);
        cancellationToken.ThrowIfCancellationRequested();
        List<R> items = [];
        await foreach (T item in source.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var value = await step(item, cancellationToken).ConfigureAwait(false);
            if (value.IsT1) return value.AsT1;
            items.Add(value.AsT0);
        }

        return new Unio<IReadOnlyList<R>, E>(items);
    }

    /// <summary>Partitions a stream once, retaining relative order within each case.</summary>
    public static async ValueTask<(IReadOnlyList<T> Left, IReadOnlyList<E> Right)> PartitionAsync<T, E>(
        this IAsyncEnumerable<Unio<T, E>> source, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        cancellationToken.ThrowIfCancellationRequested();
        List<T> left = [];
        List<E> right = [];
        await foreach (var item in source.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (item.IsT0) left.Add(item.AsT0);
            else right.Add(item.AsT1);
        }

        return (left, right);
    }

    /// <summary>Copies all successes to a caller-provided span and returns the count.</summary>
    public static int CopyT0To<T, E>(this ReadOnlySpan<Unio<T, E>> source, Span<T> destination)
    {
        int count = 0;
        foreach (ref readonly var item in source)
        {
            if (item.IsT1) continue;
            if (count == destination.Length) throw new ArgumentException("Insufficient space.", nameof(destination));
            destination[count++] = item.AsT0;
        }

        return count;
    }

    /// <summary>Collects a contiguous range in order until the first error.</summary>
    public static Unio<IReadOnlyList<T>, E> SequenceSpan<T, E>(this ReadOnlySpan<Unio<T, E>> source)
    {
        List<T> items = new(Math.Min(source.Length, 1024));
        foreach (ref readonly var item in source)
        {
            if (item.IsT1) return item.AsT1;
            items.Add(item.AsT0);
        }

        return new Unio<IReadOnlyList<T>, E>(items);
    }
}
