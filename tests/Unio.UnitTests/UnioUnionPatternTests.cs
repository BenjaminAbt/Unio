// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

#if NET11_0_OR_GREATER
using System.Runtime.CompilerServices;

namespace Unio.UnitTests;

/// <summary>
/// Tests for C# 15 union pattern matching on <c>Unio&lt;...&gt;</c> (.NET 11+). The compiler treats
/// <c>Unio&lt;...&gt;</c> as a union type, so <c>switch</c> expressions over all case types compile without a
/// discard arm, missing cases are reported (CS8509) and type patterns use the non-boxing <c>TryGetValue</c> members.
/// </summary>
public class UnioUnionPatternTests
{
    [Fact]
    public void SwitchExpression_AllCasesWithoutDiscard_SelectsActiveCase()
    {
        Assert.Equal(84, Evaluate(42));
        Assert.Equal(5, Evaluate("hello"));

        static int Evaluate(Unio<int, string> union) => union switch
        {
            int i => i * 2,
            string s => s.Length,
        };
    }

    [Fact]
    public void SwitchExpression_ValueTypeCases_SelectsActiveCase()
    {
        Assert.Equal("int", Describe(1));
        Assert.Equal("long", Describe(2L));
        Assert.Equal("double", Describe(3.0));
        Assert.Equal("bool", Describe(true));
        Assert.Equal("guid", Describe(Guid.Empty));

        static string Describe(Unio<int, long, double, bool, Guid> union) => union switch
        {
            int => "int",
            long => "long",
            double => "double",
            bool => "bool",
            Guid => "guid",
        };
    }

    [Fact]
    public void SwitchStatement_AllCases_SelectsActiveCase()
    {
        Unio<int, string, bool> union = "abc";
        string result;

        switch (union)
        {
            case int i:
                result = $"int:{i.ToString(System.Globalization.CultureInfo.InvariantCulture)}";
                break;
            case string s:
                result = $"string:{s}";
                break;
            case bool b:
                result = $"bool:{(b ? "true" : "false")}";
                break;
            default:
                result = "none";
                break;
        }

        Assert.Equal("string:abc", result);
    }

    [Fact]
    public void IsPattern_MatchesOnlyActiveCase()
    {
        Unio<int, string> union = 42;

        Assert.True(union is int);
        Assert.False(union is string);
        Assert.True(union is int value && value == 42);
    }

    [Fact]
    public void OverlappingCases_MatchTheStoredRuntimeType()
    {
        Unio<object, string> objectSlot = new((object)"hello");
        Unio<object, string> stringSlot = new("hello");
        Unio<object, int?> nullableSlot = new((object)42);

        Assert.False(objectSlot.TryGetT1(out _));
        Assert.True(objectSlot.TryGetValue(out string? text));
        Assert.Equal("hello", text);
        Assert.True(stringSlot.TryGetValue(out object? value));
        Assert.Same(text, value);
        Assert.True(nullableSlot.TryGetValue(out int? number));
        Assert.Equal(42, number);
        Assert.Equal("hello", objectSlot switch { string s => s, object => "object", null => "null" });
    }

    [Fact]
    public void ValueTypeAccess_HandlesCompatibleAndDisjointCases()
    {
        Unio<int?, object, string> union = new((int?)42);

        Assert.True(union.TryGetValue(out object? value));
        Assert.Equal(42, value);
        Assert.False(union.TryGetValue(out string? _));
    }

    [Fact]
    public void NestedPatterns_ApplyToStoredValue()
    {
        Assert.Equal("big", Classify(100));
        Assert.Equal("small", Classify(1));
        Assert.Equal("empty", Classify(string.Empty));
        Assert.Equal("text", Classify("abc"));

        static string Classify(Unio<int, string> union) => union switch
        {
            int and > 10 => "big",
            int => "small",
            string { Length: 0 } => "empty",
            string => "text",
        };
    }

    [Fact]
    public void PropertyPattern_AppliesToUnionItself()
    {
        Unio<int, string> union = "hello";

        Assert.True(union is { Index: 1, IsT1: true });
    }

    [Fact]
    public void NullValue_MatchesNullPatternOnly()
    {
        Unio<string, int> union = (string)null!;

        Assert.False(union.HasValue);
        Assert.True(union is null);
        Assert.False(union is not null);
        Assert.False(union is string);
        Assert.Equal("null", union switch { string => "string", int => "int", null => "null" });
    }

    [Fact]
    public void NullValue_WithoutNullArm_ThrowsSwitchExpressionException()
    {
        Unio<string, int> union = (string)null!;

        Assert.Throws<SwitchExpressionException>(() => union switch { string s => s.Length, int i => i });
    }

    [Fact]
    public void DefaultUnion_MatchesFirstCaseWithDefaultValue()
    {
        Unio<int, string> valueTypeFirst = default;
        Unio<string, int> referenceTypeFirst = default;

        Assert.Equal(0, valueTypeFirst switch { int i => i, string => -1 });
        Assert.True(referenceTypeFirst is null);
    }

    [Fact]
    public void Constructors_CreateSameUnionAsImplicitConversion()
    {
        Unio<int, string> fromInt = new(42);
        Unio<int, string> fromString = new("hello");

        Assert.Equal((Unio<int, string>)42, fromInt);
        Assert.Equal((Unio<int, string>)"hello", fromString);
        Assert.Equal(0, fromInt.Index);
        Assert.Equal(1, fromString.Index);
    }

    [Fact]
    public void TryGetValue_ReturnsValueOnlyForActiveNonNullCase()
    {
        Unio<int, string> union = "hello";

        Assert.True(union.TryGetValue(out string? text));
        Assert.Equal("hello", text);
        Assert.False(union.TryGetValue(out int number));
        Assert.Equal(0, number);
    }

    [Fact]
    public void TryGetValue_StoredNull_IsNotAMatchUnlikeTryGetT0()
    {
        Unio<string, int> union = (string)null!;

        Assert.True(union.TryGetT0(out _));
        Assert.False(union.TryGetValue(out string? _));
    }

    [Fact]
    public void IUnion_ExposesStoredValue()
    {
        IUnion union = (Unio<int, string>)42;

        Assert.Equal(42, union.Value);
        Assert.True(typeof(Unio<int, string>).IsDefined(typeof(UnionAttribute), inherit: false));
    }

    [Fact]
    public void NamedUnionBase_ForwardsUnionAccessPattern()
    {
        NamedIntOrString named = new(new Unio<int, string>("hello"));
        NamedIntOrString empty = new(new Unio<int, string>((string)null!));

        Assert.True(named.HasValue);
        Assert.True(named.TryGetValue(out string? text));
        Assert.Equal("hello", text);
        Assert.False(named.TryGetValue(out int _));
        Assert.False(empty.HasValue);
        Assert.Equal("hello", ((IUnion)named).Value);
    }

    [Fact]
    public void InterfacePattern_TestsStoredValueNotTheUnionStruct()
    {
        // Unio<...> implements IFormattable, ISpanFormattable and IUtf8SpanFormattable itself. As a union type,
        // `union is IFormattable` tests the stored value instead (before .NET 11 it was always true).
        Unio<int, string> number = 42;
        Unio<int, string> text = "x";

        Assert.True(number is IFormattable);
        Assert.True(number is ISpanFormattable);
        Assert.False(text is IFormattable);
        Assert.False(text is ISpanFormattable);
        Assert.False(text is IUtf8SpanFormattable);

        // The union itself still implements the interfaces.
        Assert.IsAssignableFrom<IFormattable>(text);
    }

    [Fact]
    public void OverlappingCases_SwitchUsesRuntimeTypeWhileMatchUsesSlot()
    {
        Unio<object, string> union = "x";

        Assert.Equal(1, union.Index);
        Assert.Equal("string", union.Match(static _ => "object", static _ => "string"));
        Assert.Equal("object", union switch { object => "object", null => "null" });
        Assert.Equal("string", Describe(union));

        static string Describe(Unio<object, string> value) => value switch
        {
            string => "string",
            object => "object",
            null => "null",
        };
    }

    [Fact]
    public void InterfaceCaseType_UnionConversion_StoresValue()
    {
        IShape shape = new Square(3);

        Unio<IShape, int> union = shape;

        Assert.Equal(0, union.Index);
        Assert.True(union is IShape { Area: 9 });
    }

    [Fact]
    public void ReferenceSlot_HoldingBoxedValue_MatchesValueTypeCase()
    {
        Unio<IComparable, int> comparable = new((IComparable)5);
        Unio<ValueType, int> valueType = new((ValueType)6);
        Unio<Enum, DayOfWeek> enumSlot = new((Enum)DayOfWeek.Friday);

        Assert.True(comparable.TryGetValue(out int fromComparable));
        Assert.Equal(5, fromComparable);
        Assert.True(valueType is int six && six == 6);
        Assert.True(enumSlot.TryGetValue(out DayOfWeek day));
        Assert.Equal(DayOfWeek.Friday, day);
    }

    [Fact]
    public void ReferenceSlot_ThatCannotHoldValueType_DoesNotMatch()
    {
        Unio<string, int> text = "42";
        Unio<Exception, int> error = new InvalidOperationException("x");

        Assert.False(text.TryGetValue(out int _));
        Assert.False(error.TryGetValue(out int _));
        Assert.False(error is int);
    }

    [Fact]
    public void ReferenceSlots_MatchDerivedRuntimeType()
    {
        Unio<Exception, SystemException, int> derived = new((Exception)new InvalidOperationException("Invalid state."));

        Assert.Equal(0, derived.Index);
        Assert.True(derived.TryGetValue(out SystemException? system));
        Assert.IsType<InvalidOperationException>(system);
        Assert.False(derived.TryGetValue(out int _));
    }

    [Fact]
    public void DisjointValueTypes_TryGetValueMissesForEveryOtherCase()
    {
        Unio<int, long, double, bool, Guid> union = 2.5;

        Assert.False(union.TryGetValue(out int _));
        Assert.False(union.TryGetValue(out long _));
        Assert.False(union.TryGetValue(out bool _));
        Assert.False(union.TryGetValue(out Guid _));
        Assert.True(union.TryGetValue(out double value));
        Assert.Equal(2.5, value);
    }

    [Fact]
    public void ValueSlot_MatchesInterfaceAndObjectCases()
    {
        Unio<int, IComparable, string> number = 7;
        Unio<int, object> boxed = 8;

        Assert.True(number.TryGetValue(out IComparable? comparable));
        Assert.Equal(7, comparable);
        Assert.False(number.TryGetValue(out string? _));
        Assert.True(boxed.TryGetValue(out object? value));
        Assert.Equal(8, value);
    }

    [Fact]
    public void ActiveSlotHoldingNull_DoesNotMatchOtherCases()
    {
        Unio<object, string> union = new((object)null!);

        Assert.False(union.TryGetValue(out string? _));
        Assert.False(union.TryGetValue(out object? _));
        Assert.False(union.HasValue);
    }

    private sealed class NamedIntOrString(Unio<int, string> union) : UnioBase<int, string>(union);

    internal interface IShape
    {
        int Area { get; }
    }

    private sealed class Square(int side) : IShape
    {
        public int Area => side * side;
    }
}
#endif
