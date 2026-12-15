// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Unio.SystemTextJson;

namespace Unio.SourceGenerator.UnitTests;

public class GenericJsonTests
{
    // Repeated types intentionally defeat runtime type inference. Only the discriminator
    // can restore the correct slot, including for a stored null.
    [Fact]
    public void EverySlotRoundTripsAtEveryArity()
    {
        Type[] definitions = typeof(UnioJsonConverter<,>).Assembly.GetExportedTypes();
        for (int arity = 2; arity <= 20; arity++)
        {
            Type open = Assert.Single(definitions, type =>
                string.Equals(type.Name, $"UnioJsonConverter`{arity}", StringComparison.Ordinal));
            Type converterType = open.MakeGenericType(Enumerable.Repeat(typeof(string), arity).ToArray());
            object[] arguments = [Payloads.Default, .. Enumerable.Range(0, arity).Select(static i => $"case{i}")];
            object converter = Activator.CreateInstance(converterType, arguments)!;
            var info = (JsonTypeInfo)converterType.GetMethod("CreateTypeInfo")!.Invoke(converter, null)!;
            var index = info.Type.GetProperty("Index")!;

            for (int slot = 0; slot < arity; slot++)
            {
                foreach (string value in new[] { "null", "\"text\"" })
                {
                    string json = $$"""{"type":"case{{slot}}","value":{{value}}}""";
                    object? item = JsonSerializer.Deserialize(json, info);
                    Assert.Equal(slot, index.GetValue(item));
                    Assert.Equal(json, JsonSerializer.Serialize(item, info));
                }
            }

            Assert.Throws<JsonException>(() => JsonSerializer.Deserialize("""{"type":"Case0","value":null}""", info));
        }
    }

    [Fact]
    public void MixedTypesUseDeclaredMetadata()
    {
        var info = new UnioJsonConverter<int, string, long>(Payloads.Default, "short", "text", "large").CreateTypeInfo();
        Unio<int, string, long> number = 7L;
        Assert.Equal(number, JsonSerializer.Deserialize(JsonSerializer.Serialize(number, info), info));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize("""{"type":"short","value":null}""", info));
        Assert.Throws<ArgumentException>(() => new UnioJsonConverter<int, string, long>(Payloads.Default, "a", "b", "a"));
        Assert.Throws<ArgumentException>(() => new UnioJsonConverter<int, string, long>(Payloads.Default, "a", " ", "c"));
    }
}
