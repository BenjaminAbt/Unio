// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

using System.Reflection;

namespace Unio.SourceGenerator.UnitTests;

/// <summary>
/// Named unions whose case types C# does not allow in user-defined conversions: interfaces (CS0552) and base
/// types such as <see cref="object"/> (CS0553). The generator omits the implicit operator for these case types;
/// the public constructor creates them, on .NET 11 also the C# 15 union conversion.
/// </summary>
public class GeneratedConversionRestrictionTests
{
    [Fact]
    public void InterfaceCase_Constructor_StoresValue()
    {
        Square square = new(3);

        ShapeOrCount union = new(square);

        Assert.Equal(0, union.Index);
        Assert.Same(square, union.AsT0);
        Assert.Equal(9, union.Match(static s => s.Area, static c => c));
    }

    [Fact]
    public void InterfaceCase_OtherCaseKeepsImplicitConversion()
    {
        ShapeOrCount union = 5;

        Assert.Equal(1, union.Index);
        Assert.Equal(5, union.AsT1);
    }

    [Fact]
    public void ObjectCase_Constructor_StoresValueInObjectSlot()
    {
        AnythingOrCount anything = new((object)"text");
        AnythingOrCount count = new(5);
        AnythingOrCount converted = 6;

        Assert.Equal(0, anything.Index);
        Assert.Equal("text", anything.AsT0);
        Assert.Equal(1, count.Index);
        Assert.Equal(1, converted.Index);
    }

    [Fact]
    public void ImplicitOperators_ExistOnlyForAllowedCaseTypes()
    {
        Assert.Equal([typeof(int)], ImplicitOperatorSources(typeof(ShapeOrCount)));
        Assert.Equal([typeof(int)], ImplicitOperatorSources(typeof(AnythingOrCount)));
        Assert.Equal([typeof(string), typeof(int)], ImplicitOperatorSources(typeof(StringOrInt)));
    }

    [Fact]
    public void Equality_WorksForInterfaceCase()
    {
        Square square = new(2);

        Assert.Equal(new ShapeOrCount(square), new ShapeOrCount(square));
        Assert.NotEqual(new ShapeOrCount(square), new ShapeOrCount(new Square(2)));
    }

#if NET11_0_OR_GREATER
    [Fact]
    public void InterfaceCase_UnionConversion_StoresValue()
    {
        IShape shape = new Square(4);

        ShapeOrCount union = shape;

        Assert.Equal(0, union.Index);
        Assert.True(union is IShape { Area: 16 });
    }
#endif

    private static Type[] ImplicitOperatorSources(Type unionType) =>
        unionType.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Where(static m => string.Equals(m.Name, "op_Implicit", StringComparison.Ordinal) && m.ReturnType == m.DeclaringType)
            .Select(static m => m.GetParameters()[0].ParameterType)
            .OrderBy(static t => t == typeof(int) ? 1 : 0)
            .ToArray();
}
