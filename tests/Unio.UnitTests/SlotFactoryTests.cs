// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

namespace Unio.UnitTests;

public class SlotFactoryTests
{
    [Fact]
    public void RepeatedCasesHaveIndependentIdentity()
    {
        var left = Unio<string?, string?>.FromT0(null);
        var right = Unio<string?, string?>.FromT1(null);
        Assert.NotEqual(left, right);
        Assert.True(right.TryGetT1(out string? payload));
        Assert.Null(payload);
        Assert.Equal(left, default);
    }

    [Fact]
    public void EachFactorySelectsItsOwnSlot()
    {
        for (int n = 2; n <= 20; n++)
        {
            var definition = typeof(Unio<,>).Assembly.GetType($"Unio.Unio`{n}")!;
            var type = definition.MakeGenericType(Enumerable.Repeat(typeof(int), n).ToArray());
            for (int i = 0; i < n; i++)
            {
                object result = type.GetMethod($"FromT{i}")!.Invoke(null, [42])!;
                Assert.Equal(i, type.GetProperty("Index")!.GetValue(result));
                Assert.Equal(42, type.GetProperty($"AsT{i}")!.GetValue(result));
            }
        }
    }
}
