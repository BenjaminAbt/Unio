// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

#if NET11_0_OR_GREATER
using System.Text.Json;

namespace Unio.SourceGenerator.UnitTests;

/// <summary>
/// Reflection-based System.Text.Json on .NET 11 treats source-generated named unions as C# union types: it writes the
/// stored value and selects the case type from the JSON token kind when reading.
/// </summary>
public class GeneratedUnionJsonTests
{
    [Fact]
    public void Serialize_WritesStoredValue()
    {
        Assert.Equal("42", JsonSerializer.Serialize((StringOrInt)42));
        Assert.Equal("\"text\"", JsonSerializer.Serialize((StringOrInt)"text"));
    }

    [Fact]
    public void Deserialize_SelectsCaseFromTokenKind()
    {
        StringOrInt? number = JsonSerializer.Deserialize<StringOrInt>("42");
        StringOrInt? text = JsonSerializer.Deserialize<StringOrInt>("\"text\"");

        Assert.NotNull(number);
        Assert.Equal(1, number.Index);
        Assert.Equal(42, number.AsT1);
        Assert.NotNull(text);
        Assert.Equal(0, text.Index);
        Assert.Equal("text", text.AsT0);
    }

    [Fact]
    public void Deserialize_TokenKindWithoutCase_Throws()
    {
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<StringOrInt>("true"));
    }
}
#endif
