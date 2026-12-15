// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

using Unio.Testing;
using Xunit;

namespace Unio.Validation.UnitTests;

public class IntegrationTests
{
    [Fact]
    public void AccumulatesWithoutChangingInput()
    {
        var success = 42.ValidateAll<int, string>(static n => n + 1);
        Assert.Equal(42, success.RequireT0());
        var failed = 42.ValidateAll<int, string?>(static _ => "a", static _ => 99, static _ => (string?)null);
        Assert.Equal(new string?[] { "a", null }, failed.RequireT1());
        Assert.Equal(3, Assert.Single(new Unio<int, string>[] { 3 }.Collect().RequireT0()));
        Assert.Equal(new[] { "a", "b" }, new Unio<int, string>[] { 2, "a", 3, "b" }.Collect().RequireT1());
        Assert.Empty(Array.Empty<Unio<int, string>>().Collect().RequireT0());
    }

    [Fact]
    public void AssertionsCheckSlotBeforeValue()
    {
        Unio<string?, int> missing = (string?)null;
        Unio<string?, int> number = 1;
        Assert.Null(missing.RequireT0());
        Assert.Throws<InvalidOperationException>(() => number.RequireT0());
        Assert.Throws<InvalidOperationException>(() => missing.RequireT1());
        UnionAssert.RequireEqual("OK", "ok", StringComparer.OrdinalIgnoreCase);
        UnionAssert.RequireEqual(1, number.RequireT1());
        Assert.Throws<InvalidOperationException>(() => UnionAssert.RequireEqual(2, number.RequireT1()));
    }
}
