// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

using System.Text.Json;
using Unio.SystemTextJson;

namespace Unio.SourceGenerator.UnitTests;

public class ReaderTests
{
    private class MissingReader() : UnioJsonConverter<int>(Payloads.Default)
    {
        public override void Write(Utf8JsonWriter writer, int value, JsonSerializerOptions options)
            => WriteCase(writer, "i", value);
    }

    private sealed class LegacyReader : MissingReader
    {
        protected override int ReadCase(string name, JsonElement value) => value.GetInt32();
    }

    [Fact]
    public void ExistingElementConvertersStillReadPayloads()
    {
        var info = new LegacyReader().CreateTypeInfo();
        string json = JsonSerializer.Serialize(17, info);
        Assert.Equal(17, JsonSerializer.Deserialize(json, info));
        Assert.Throws<NotSupportedException>(() => JsonSerializer.Deserialize(json, new MissingReader().CreateTypeInfo()));
    }

    [Theory]
    [InlineData("{")]
    [InlineData("{\"value\":[1,")]
    [InlineData("{\"type\":")]
    [InlineData("{\"value\":")]
    [InlineData("{\"type\":\"n\",\"value\":1,\"extra\":2}")]
    public void PartialAndUnexpectedFieldsFail(string json)
    {
        var reader = new Utf8JsonReader(System.Text.Encoding.UTF8.GetBytes(json), isFinalBlock: false, state: default);
        Assert.True(reader.Read());
        var converter = new UnioJsonConverter<int, string>(Payloads.Default, "n", "s");
        try
        {
            converter.Read(ref reader, typeof(Unio<int, string>), Payloads.Default.Options);
            Assert.Fail("Invalid envelope was accepted.");
        }
        catch (JsonException) { }
    }

    [Fact]
    public void ReversedEscapedFieldsLeaveNextValueIntact()
    {
        var converter = new UnioJsonConverter<int, string>(Payloads.Default, "n", "s");
        var reader = new Utf8JsonReader("""[{"v\u0061lue":7,"type":"\u006e"},9]"""u8);
        Assert.True(reader.Read());
        Assert.True(reader.Read());
        Assert.Equal(7, converter.Read(ref reader, typeof(Unio<int, string>), Payloads.Default.Options).AsT0);
        Assert.True(reader.Read());
        Assert.Equal(9, reader.GetInt32());
    }
}
