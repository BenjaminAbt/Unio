// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

namespace Unio.Testing;

/// <summary>Test framework independent assertions. Successful assertions return the typed payload.</summary>
public static class UnionAssert
{
    /// <summary>Requires the first case, including a stored null.</summary>
    public static T RequireT0<T, E>(this Unio<T, E> value)
        => value.IsT0 ? value.AsT0 : throw Mismatch(0, value.Index);

    /// <summary>Requires the second case, including a stored null.</summary>
    public static E RequireT1<T, E>(this Unio<T, E> value)
        => value.IsT1 ? value.AsT1 : throw Mismatch(1, value.Index);

    /// <summary>Requires equal payloads using the supplied or default comparer.</summary>
    public static void RequireEqual<T>(T expected, T actual, IEqualityComparer<T>? comparer = null)
    {
        if (!(comparer ?? EqualityComparer<T>.Default).Equals(expected, actual))
            throw new InvalidOperationException("The selected union payload differs from the expected value.");
    }

    private static InvalidOperationException Mismatch(int expected, int actual)
        => new($"Expected case T{expected} but found T{actual}.");
}
