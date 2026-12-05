// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

#if NET11_0_OR_GREATER
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Unio.UnitTests;

/// <summary>
/// System.Text.Json on .NET 11 treats <c>Unio&lt;...&gt;</c> as a C# union type: serialization writes the stored
/// value, deserialization selects the case type from the JSON token kind. These tests pin that behavior.
/// </summary>
public class UnioJsonTests
{
    [Fact]
    public void Serialize_WritesStoredValue()
    {
        Assert.Equal("42", JsonSerializer.Serialize((Unio<int, string>)42));
        Assert.Equal("\"text\"", JsonSerializer.Serialize((Unio<int, string>)"text"));
        Assert.Equal("{\"Id\":7}", JsonSerializer.Serialize((Unio<Order, int>)new Order(7)));
    }

    [Fact]
    public void Serialize_DefaultWithNullFirstSlot_WritesNull()
    {
        Assert.Equal("null", JsonSerializer.Serialize(default(Unio<string, int>)));
        Assert.Equal("0", JsonSerializer.Serialize(default(Unio<int, string>)));
    }

    [Fact]
    public void Deserialize_SelectsCaseFromTokenKind()
    {
        Unio<int, string> number = JsonSerializer.Deserialize<Unio<int, string>>("42");
        Unio<int, string> text = JsonSerializer.Deserialize<Unio<int, string>>("\"text\"");

        Assert.Equal(0, number.Index);
        Assert.Equal(42, number.AsT0);
        Assert.Equal(1, text.Index);
        Assert.Equal("text", text.AsT1);
    }

    [Fact]
    public void Deserialize_Null_StoresNullInNullableCase()
    {
        Unio<int, string> union = JsonSerializer.Deserialize<Unio<int, string>>("null");

        Assert.Equal(1, union.Index);
        Assert.False(union.HasValue);
    }

    [Fact]
    public void Deserialize_AmbiguousTokenKind_Throws()
    {
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Unio<int, long>>("42"));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Unio<Order, Customer>>("{\"Id\":1}"));
    }

    [Fact]
    public void Deserialize_TokenKindWithoutCase_Throws()
    {
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Unio<int, string>>("true"));
    }

    [Fact]
    public void RoundTrip_AsProperty()
    {
        Envelope original = new((Unio<int, string>)"payload");

        string json = JsonSerializer.Serialize(original);
        Envelope? restored = JsonSerializer.Deserialize<Envelope>(json);

        Assert.Equal("{\"Payload\":\"payload\"}", json);
        Assert.NotNull(restored);
        Assert.Equal(original.Payload, restored.Payload);
    }

    [Fact]
    public void SourceGeneratedContext_RoundTrips()
    {
        string json = JsonSerializer.Serialize((Unio<int, string>)42, UnioJsonContext.Default.UnioInt32String);
        Unio<int, string> restored = JsonSerializer.Deserialize("\"text\"", UnioJsonContext.Default.UnioInt32String);

        Assert.Equal("42", json);
        Assert.Equal(1, restored.Index);
        Assert.Equal("text", restored.AsT1);
    }

    public sealed record Order(int Id);

    public sealed record Customer(int Id);

    public sealed record Envelope(Unio<int, string> Payload);
}

[JsonSerializable(typeof(Unio<int, string>))]
internal sealed partial class UnioJsonContext : JsonSerializerContext;
#endif
