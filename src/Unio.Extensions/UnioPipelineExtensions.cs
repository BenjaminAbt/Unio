// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

namespace Unio.Extensions;

/// <summary>Composes two-case unions. Collection operations treat T0 as success and T1 as failure.</summary>
public static class UnioPipelineExtensions
{
    /// <summary>Runs a fallible step on T0 and propagates T1 unchanged.</summary>
    public static Unio<TResult, T1> FlatMapT0<T0, T1, TResult>(this Unio<T0, T1> value, Func<T0, Unio<TResult, T1>> step)
        => value.IsT0 ? step(value.AsT0) : new Unio<TResult, T1>(value.AsT1);

    /// <summary>Runs a fallible step on T1 and propagates T0 unchanged.</summary>
    public static Unio<T0, TResult> FlatMapT1<T0, T1, TResult>(this Unio<T0, T1> value, Func<T1, Unio<T0, TResult>> step)
        => value.IsT1 ? step(value.AsT1) : new Unio<T0, TResult>(value.AsT0);

    /// <summary>Collapses a nested success case with the same error type.</summary>
    public static Unio<T, TError> Flatten<T, TError>(this Unio<Unio<T, TError>, TError> value)
        => value.FlatMapT0(static inner => inner);

    /// <summary>Transforms both case types, invoking only the active handler.</summary>
    public static Unio<TLeft, TRight> MapAll<T0, T1, TLeft, TRight>(this Unio<T0, T1> value, Func<T0, TLeft> left, Func<T1, TRight> right)
        => value.BiMap(left, right);

    /// <summary>Runs the handler for the active case or the common fallback if omitted.</summary>
    public static TResult MatchOr<T0, T1, TResult>(this Unio<T0, T1> value, Func<TResult> fallback,
        Func<T0, TResult>? whenT0 = null, Func<T1, TResult>? whenT1 = null)
        => value.IsT0 ? (whenT0 is null ? fallback() : whenT0(value.AsT0)) : (whenT1 is null ? fallback() : whenT1(value.AsT1));

    /// <summary>Replaces a rejected T0 with the supplied T1.</summary>
    public static Unio<T0, T1> WhereT0<T0, T1>(this Unio<T0, T1> value, Func<T0, bool> predicate, T1 error)
        => value.IsT0 && !predicate(value.AsT0) ? new Unio<T0, T1>(error) : value;

    /// <summary>Returns T0 or throws the exception produced from T1.</summary>
    public static T0 GetT0OrThrow<T0, T1>(this Unio<T0, T1> value, Func<T1, Exception> exception)
        => value.IsT0 ? value.AsT0 : throw exception(value.AsT1);

    /// <summary>Pairs two successes or propagates the first error from left to right.</summary>
    public static Unio<(TLeft Left, TRight Right), TError> Zip<TLeft, TRight, TError>(
        this Unio<TLeft, TError> left, Unio<TRight, TError> right)
    {
        if (left.IsT1) return left.AsT1;
        if (right.IsT1) return right.AsT1;
        return (left.AsT0, right.AsT0);
    }

    /// <summary>Collects successes in order, stopping at the first error.</summary>
    public static Unio<IReadOnlyList<T>, TError> Sequence<T, TError>(this IEnumerable<Unio<T, TError>> values)
        => values.Traverse(static value => value);

    /// <summary>Maps the input once, stopping at the first error.</summary>
    public static Unio<IReadOnlyList<T>, TError> Traverse<TSource, T, TError>(
        this IEnumerable<TSource> source, Func<TSource, Unio<T, TError>> step)
    {
        // An unknown count is reported as zero without starting enumeration.
        source.TryGetNonEnumeratedCount(out int count);
        ArgumentNullException.ThrowIfNull(step);
        // Bound speculative allocation for streams that may fail on the first item.
        List<T> results = new(Math.Min(count, 1024));
        foreach (TSource item in source)
        {
            Unio<T, TError> result = step(item);
            if (result.IsT1) return result.AsT1;
            results.Add(result.AsT0);
        }

        return new Unio<IReadOnlyList<T>, TError>(results);
    }

    /// <summary>Splits the input in a single pass, preserving relative order in each list.</summary>
    public static (IReadOnlyList<T0> Left, IReadOnlyList<T1> Right) Partition<T0, T1>(this IEnumerable<Unio<T0, T1>> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        List<T0> left = [];
        List<T1> right = [];
        foreach (Unio<T0, T1> value in values)
        {
            if (value.IsT0) left.Add(value.AsT0);
            else right.Add(value.AsT1);
        }

        return (left, right);
    }

    /// <summary>Lazily extracts T0 values, including any stored nulls.</summary>
    public static IEnumerable<T0> OfT0<T0, T1>(this IEnumerable<Unio<T0, T1>> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        foreach (Unio<T0, T1> value in values)
        {
            if (value.IsT0) yield return value.AsT0;
        }
    }

    /// <summary>Invokes only the active asynchronous function.</summary>
    public static ValueTask<TResult> FoldValueAsync<T0, T1, TResult>(this Unio<T0, T1> value,
        Func<T0, ValueTask<TResult>> whenT0, Func<T1, ValueTask<TResult>> whenT1)
        => value.Match(whenT0, whenT1);

    /// <summary>Invokes only the active asynchronous action.</summary>
    public static ValueTask SwitchValueAsync<T0, T1>(this Unio<T0, T1> value,
        Func<T0, ValueTask> whenT0, Func<T1, ValueTask> whenT1)
        => value.Match(whenT0, whenT1);

    /// <summary>Asynchronously maps T0, preserving the other case.</summary>
    public static ValueTask<Unio<TResult, T1>> BindT0ValueAsync<T0, T1, TResult>(
        this Unio<T0, T1> value, Func<T0, ValueTask<TResult>> step)
    {
        if (value.IsT1) return new(new Unio<TResult, T1>(value.AsT1));
        var pending = Invoke(value.AsT0, step);
        return pending.IsCompletedSuccessfully
            ? new(new Unio<TResult, T1>(pending.Result))
            : AwaitResult(pending);

        static async ValueTask<Unio<TResult, T1>> AwaitResult(ValueTask<TResult> pending)
            => await pending.ConfigureAwait(false);
    }

    /// <summary>Observes T0 asynchronously and returns the original union.</summary>
    public static ValueTask<Unio<T0, T1>> TapT0ValueAsync<T0, T1>(
        this Unio<T0, T1> value, Func<T0, ValueTask> action)
        => value.IsT0 ? Observe(value, value.AsT0, action) : new(value);

    /// <summary>Asynchronously maps T1, preserving the other case.</summary>
    public static ValueTask<Unio<T0, TResult>> BindT1ValueAsync<T0, T1, TResult>(
        this Unio<T0, T1> value, Func<T1, ValueTask<TResult>> step)
    {
        if (value.IsT0) return new(new Unio<T0, TResult>(value.AsT0));
        var pending = Invoke(value.AsT1, step);
        return pending.IsCompletedSuccessfully
            ? new(new Unio<T0, TResult>(pending.Result))
            : AwaitResult(pending);

        static async ValueTask<Unio<T0, TResult>> AwaitResult(ValueTask<TResult> pending)
            => await pending.ConfigureAwait(false);
    }

    /// <summary>Observes T1 asynchronously and returns the original union.</summary>
    public static ValueTask<Unio<T0, T1>> TapT1ValueAsync<T0, T1>(
        this Unio<T0, T1> value, Func<T1, ValueTask> action)
        => value.IsT1 ? Observe(value, value.AsT1, action) : new(value);

    // Capture synchronous callback failures so the slow path preserves async cancellation semantics.
    private static ValueTask<TResult> Invoke<T, TResult>(T item, Func<T, ValueTask<TResult>> step)
    {
        try { return step(item); }
        catch (Exception error) { return ValueTask.FromException<TResult>(error); }
    }

    private static ValueTask<Unio<T0, T1>> Observe<T0, T1, T>(
        Unio<T0, T1> value, T item, Func<T, ValueTask> action)
    {
        ValueTask pending;
        try { pending = action(item); }
        catch (Exception error) { pending = ValueTask.FromException(error); }
        if (!pending.IsCompletedSuccessfully) return AwaitAction(value, pending);

        // A completed IValueTaskSource still requires exactly one GetResult call.
        pending.GetAwaiter().GetResult();
        return new(value);

        static async ValueTask<Unio<T0, T1>> AwaitAction(Unio<T0, T1> original, ValueTask work)
        {
            await work.ConfigureAwait(false);
            return original;
        }
    }
}
