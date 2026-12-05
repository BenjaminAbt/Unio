// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

#if NET11_0_OR_GREATER
namespace Unio.UnitTests;

/// <summary>
/// Tests for the internal <see cref="UnionValue"/> helpers behind <c>TryGetValue</c>: which stored slot types can
/// match which case types, and the type test itself.
/// </summary>
public class UnionValueTests
{
    public static TheoryData<Type, Type, bool> MatchCases => new()
    {
        // Value-type slots hold exactly their own type.
        { typeof(int), typeof(int), true },
        { typeof(int), typeof(long), false },
        { typeof(int), typeof(object), true },
        { typeof(int), typeof(ValueType), true },
        { typeof(int), typeof(IComparable), true },
        { typeof(int), typeof(string), false },
        { typeof(int), typeof(int?), true },
        { typeof(int?), typeof(int), true },
        { typeof(int?), typeof(long?), false },
        { typeof(DayOfWeek), typeof(Enum), true },
        { typeof(DayOfWeek), typeof(int), false },
        { typeof(int), typeof(DayOfWeek), false },

        // Reference slots holding a boxed value type.
        { typeof(object), typeof(int), true },
        { typeof(object), typeof(int?), true },
        { typeof(ValueType), typeof(Guid), true },
        { typeof(Enum), typeof(DayOfWeek), true },
        { typeof(IComparable), typeof(int), true },
        { typeof(IDisposable), typeof(int), false },
        { typeof(string), typeof(int), false },
        { typeof(Exception), typeof(Guid), false },

        // Reference slots holding reference types: derived runtime types can match.
        { typeof(string), typeof(object), true },
        { typeof(object), typeof(string), true },
        { typeof(Exception), typeof(ArgumentException), true },
        { typeof(ArgumentException), typeof(Exception), true },
        { typeof(Exception), typeof(IDisposable), true },
    };

    [Theory]
    [MemberData(nameof(MatchCases))]
    public void CanMatch_ReturnsWhetherAStoredValueCanMatchTheCaseType(Type slot, Type caseType, bool expected)
    {
        Assert.Equal(expected, UnionValue.CanMatch(slot, caseType));
    }

    [Fact]
    public void CanMatch_IsConservativeForUnrelatedReferenceTypes()
    {
        // A sealed string slot can never hold an Exception, but reference slots are never ruled out.
        Assert.True(UnionValue.CanMatch(typeof(string), typeof(Exception)));
    }

    [Fact]
    public void CanMatchOtherSlot_IgnoresTheTargetSlotItself()
    {
        Type[] disjoint = [typeof(int), typeof(long), typeof(Guid)];
        Type[] overlapping = [typeof(object), typeof(string), typeof(int)];

        Assert.False(UnionValue.CanMatchOtherSlot(disjoint, 0));
        Assert.False(UnionValue.CanMatchOtherSlot(disjoint, 2));
        Assert.True(UnionValue.CanMatchOtherSlot(overlapping, 0));
        Assert.True(UnionValue.CanMatchOtherSlot(overlapping, 1));
        Assert.True(UnionValue.CanMatchOtherSlot(overlapping, 2));
    }

    [Fact]
    public void CanMatchOtherSlot_StringAndValueTypes_AreDisjoint()
    {
        Type[] caseTypes = [typeof(int), typeof(string), typeof(bool), typeof(double), typeof(long)];

        for (int target = 0; target < caseTypes.Length; target++)
        {
            Assert.False(UnionValue.CanMatchOtherSlot(caseTypes, target));
        }
    }

    [Fact]
    public void TryGet_MatchesRuntimeTypeLikeIsPattern()
    {
        Assert.True(UnionValue.TryGet<object, string>("x", out string? text));
        Assert.Equal("x", text);
        Assert.True(UnionValue.TryGet<object, int>(5, out int number));
        Assert.Equal(5, number);
        Assert.True(UnionValue.TryGet<int, object>(6, out object? boxed));
        Assert.Equal(6, boxed);
        Assert.True(UnionValue.TryGet<int?, int>(7, out int unwrapped));
        Assert.Equal(7, unwrapped);
    }

    [Fact]
    public void TryGet_ImpossibleOrNull_ReturnsDefault()
    {
        Assert.False(UnionValue.TryGet<int, long>(5, out long number));
        Assert.Equal(0, number);
        Assert.False(UnionValue.TryGet<int?, int>(null, out int fromNull));
        Assert.Equal(0, fromNull);
        Assert.False(UnionValue.TryGet<object?, string>(null, out string? text));
        Assert.Null(text);
        Assert.False(UnionValue.TryGet<object, string>(5, out string? wrongType));
        Assert.Null(wrongType);
    }
}
#endif
