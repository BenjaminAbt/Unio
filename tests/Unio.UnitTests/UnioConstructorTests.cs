// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

namespace Unio.UnitTests;

/// <summary>
/// Tests for the public single-value constructors of <c>Unio&lt;...&gt;</c>, available on every target framework.
/// They create the same union as the implicit conversions and also work for interface case types, for which
/// C# does not apply user-defined implicit conversions.
/// </summary>
public class UnioConstructorTests
{
    [Fact]
    public void Constructor_PerCaseType_SelectsMatchingSlot()
    {
        Unio<int, string> fromInt = new(42);
        Unio<int, string> fromString = new("hello");

        Assert.Equal(0, fromInt.Index);
        Assert.Equal(42, fromInt.AsT0);
        Assert.Equal(1, fromString.Index);
        Assert.Equal("hello", fromString.AsT1);
    }

    [Fact]
    public void Constructor_EqualsImplicitConversion()
    {
        Assert.Equal((Unio<int, string, bool>)42, new Unio<int, string, bool>(42));
        Assert.Equal((Unio<int, string, bool>)"x", new Unio<int, string, bool>("x"));
        Assert.Equal((Unio<int, string, bool>)true, new Unio<int, string, bool>(true));
    }

    [Fact]
    public void Constructor_MostSpecificOverload_MatchesImplicitConversion()
    {
        Unio<long, int> fromInt = new(5);
        Unio<long, int> converted = 5;

        Assert.Equal(1, fromInt.Index);
        Assert.Equal(converted, fromInt);
    }

    [Fact]
    public void Constructor_InterfaceCaseType_StoresValueInInterfaceSlot()
    {
        IShape shape = new Square(2);

        Unio<IShape, int> union = new(shape);

        Assert.Equal(0, union.Index);
        Assert.Same(shape, union.AsT0);
        Assert.Equal(4, union.Match(static s => s.Area, static count => count));
    }

    [Fact]
    public void Constructor_NullReference_StoresNullInSlot()
    {
        Unio<int, string?> union = new((string?)null);

        Assert.Equal(1, union.Index);
        Assert.Null(union.AsT1);
    }

    /// <summary>Interface case type: <c>Unio&lt;IShape, int&gt; u = shape;</c> needs a C# 15 union conversion.</summary>
    internal interface IShape
    {
        int Area { get; }
    }

    private sealed class Square(int side) : IShape
    {
        public int Area => side * side;
    }
}
