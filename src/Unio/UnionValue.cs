// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

#if NET11_0_OR_GREATER
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace Unio;

/// <summary>
/// Helpers for the C# 15 non-boxing union access pattern (<c>TryGetValue</c>): decides whether a value stored in
/// one slot can match the case type of another slot without boxing value types for impossible type tests.
/// </summary>
internal static class UnionValue
{
    /// <summary>Tests the runtime type of <paramref name="source"/> like <c>source is TTarget</c>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool TryGet<TSource, TTarget>(TSource source, [MaybeNullWhen(false), NotNullWhen(true)] out TTarget value)
    {
        // typeof(TSource).IsValueType is a JIT constant, also in shared generic code. Reference slots therefore skip the
        // static lookup; value slots skip an impossible type test before it can box the stored value.
        if ((!typeof(TSource).IsValueType || ValueSlot<TSource, TTarget>.CanMatch) && source is TTarget match)
        {
            value = match;
            return true;
        }

        value = default;
        return false;
    }

    /// <summary>
    /// Returns <see langword="true"/> if a slot other than <paramref name="target"/> can hold a non-<see langword="null"/>
    /// value whose runtime type matches the case type at <paramref name="target"/>.
    /// </summary>
    internal static bool CanMatchOtherSlot(Type[] caseTypes, int target)
    {
        for (int slot = 0; slot < caseTypes.Length; slot++)
        {
            if (slot != target && CanMatch(caseTypes[slot], caseTypes[target]))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Returns <see langword="true"/> if a non-<see langword="null"/> value stored as <paramref name="source"/> can have a
    /// runtime type that a type pattern for <paramref name="target"/> matches. The answer is conservative: <see langword="true"/>
    /// whenever a match cannot be ruled out.
    /// </summary>
    internal static bool CanMatch(Type source, Type target)
    {
        Type sourceType = Nullable.GetUnderlyingType(source) ?? source;
        Type targetType = Nullable.GetUnderlyingType(target) ?? target;
        if (targetType.IsAssignableFrom(sourceType))
        {
            return true;
        }

        // A value-type slot always holds exactly its own type.
        if (sourceType.IsValueType)
        {
            return false;
        }

        // A reference slot holds a value type only as a box, which the slot type must be able to reference
        // (object, ValueType, Enum or an implemented interface).
        if (targetType.IsValueType)
        {
            return sourceType.IsAssignableFrom(targetType);
        }

        // Reference to reference: the runtime type may derive from the slot type or implement the target.
        return true;
    }

    private static class ValueSlot<TSource, TTarget>
    {
        internal static bool CanMatch { get; } = UnionValue.CanMatch(typeof(TSource), typeof(TTarget));
    }
}
#endif
