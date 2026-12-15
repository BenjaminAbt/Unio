// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

namespace Unio.Validation;

/// <summary>Evaluates independent validation rules in declaration order.</summary>
public static class ValidationExtensions
{
    /// <summary>Runs every rule, returning the original input on success or every error in order.</summary>
    public static Unio<T, IReadOnlyList<E>> ValidateAll<T, E>(this T input, params Func<T, Unio<T, E>>[] rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        List<E>? errors = null;
        foreach (var rule in rules)
        {
            ArgumentNullException.ThrowIfNull(rule, nameof(rules));
            var outcome = rule(input);
            if (outcome.IsT1) (errors ??= []).Add(outcome.AsT1);
        }

        return errors is null ? new Unio<T, IReadOnlyList<E>>(input) : new Unio<T, IReadOnlyList<E>>(errors);
    }

    /// <summary>Accumulates validation errors in one pass. Successes are returned only if all items passed.</summary>
    public static Unio<IReadOnlyList<T>, IReadOnlyList<E>> Collect<T, E>(this IEnumerable<Unio<T, E>> results)
    {
        ArgumentNullException.ThrowIfNull(results);
        List<T> values = [];
        List<E> errors = [];
        foreach (var result in results)
        {
            if (result.IsT1) errors.Add(result.AsT1);
            else if (errors.Count == 0) values.Add(result.AsT0);
        }

        return errors.Count == 0 ? new Unio<IReadOnlyList<T>, IReadOnlyList<E>>(values)
            : new Unio<IReadOnlyList<T>, IReadOnlyList<E>>(errors);
    }
}
