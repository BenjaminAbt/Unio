// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

#if NET11_0_OR_GREATER
using System.Runtime.CompilerServices;

namespace Unio.SourceGenerator.UnitTests;

/// <summary>
/// Tests for C# 15 union pattern matching on source-generated named unions (.NET 11+): the generator marks them
/// with <c>[Union]</c>, so <c>switch</c> expressions and <c>is</c> patterns match the stored value directly.
/// </summary>
public class GeneratedUnionPatternTests
{
    [Fact]
    public void GeneratedNamedUnion_IsMarkedAsUnionType()
    {
        Assert.True(typeof(StringOrInt).IsDefined(typeof(UnionAttribute), inherit: false));
        Assert.True(typeof(BigUnion).IsDefined(typeof(UnionAttribute), inherit: false));
    }

    [Fact]
    public void SwitchExpression_AllCasesWithoutDiscard_SelectsActiveCase()
    {
        Assert.Equal(5, Evaluate("hello"));
        Assert.Equal(42, Evaluate(42));

        static int Evaluate(StringOrInt union) => union switch
        {
            string s => s.Length,
            int i => i,
        };
    }

    [Fact]
    public void SwitchExpression_HighArity_SelectsActiveCase()
    {
        Assert.Equal("int", Describe(1));
        Assert.Equal("string", Describe("x"));
        Assert.Equal("bool", Describe(true));
        Assert.Equal("double", Describe(1.5));
        Assert.Equal("long", Describe(2L));
        Assert.Equal("byte", Describe((byte)3));
        Assert.Equal("float", Describe(4f));
        Assert.Equal("char", Describe('c'));
        Assert.Equal("decimal", Describe(5m));

        static string Describe(BigUnion union) => union switch
        {
            int => "int",
            string => "string",
            bool => "bool",
            double => "double",
            long => "long",
            byte => "byte",
            float => "float",
            char => "char",
            decimal => "decimal",
        };
    }

    [Fact]
    public void IsPattern_MatchesOnlyActiveCase()
    {
        Result3 union = true;

        Assert.True(union is bool flag && flag);
        Assert.False(union is int);
        Assert.False(union is string);
    }

    [Fact]
    public void OverlappingCases_MatchTheRuntimeTypeThroughTheUnionProvider()
    {
        BaseOrDerived union = new((PatternBase)new PatternDerived());

        Assert.False(union.TryGetT1(out _));
        Assert.True(union is PatternDerived);
    }

    [Fact]
    public void NullPattern_MatchesNullReferenceAndNullValue()
    {
        StringOrInt? missing = null;
        StringOrInt nullValue = (string)null!;
        StringOrInt value = "hello";

        Assert.True(missing is null);
        Assert.True(nullValue is null);
        Assert.False(value is null);

        // The equality operator still compares the references.
        Assert.False(nullValue == null);
    }
}

[GenerateUnio]
internal partial class BaseOrDerived : UnioBase<PatternBase, PatternDerived>;

internal class PatternBase;

internal sealed class PatternDerived : PatternBase;
#endif
