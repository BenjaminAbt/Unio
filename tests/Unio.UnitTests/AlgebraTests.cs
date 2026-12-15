// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

namespace Unio.UnitTests;

public class AlgebraTests
{
    [Fact]
    public void IdentityCompositionAndPickPreserveSlotAndValue()
    {
        const int seed = 0x271828;
        Random random = new(seed);
        for (int i = 0; i < 10_000; i++)
        {
            int number = random.Next(int.MinValue, int.MaxValue);
            Unio<int, string?, long> value = random.Next(4) switch
            {
                0 => new(number),
                1 => new((string?)null),
                2 => new(number.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                _ => new((long)number)
            };
            Assert.Equal(value, value.MapT0(static n => n));
            var first = value.MapT0(static n => (long)n * 2).MapT0(static n => n + 3);
            var composed = value.MapT0(static n => (long)n * 2 + 3);
            Assert.Equal(first, composed);
            Assert.Equal(first.GetHashCode(), composed.GetHashCode());
            if (value.TryPickT0(out int picked, out var remaining)) Assert.Equal(number, picked);
            else
            {
                Assert.Equal(value.Index - 1, remaining.Index);
                Assert.Equal(value.Value, remaining.Value);
            }
        }
    }
}
