// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

using System.Text;
using System.Text.Json;
using Unio.SystemTextJson;

namespace Unio.SourceGenerator.UnitTests;

public class EnvelopePropertyTests
{
    [Fact]
    public void MutationsAgreeWithIndependentEnvelopeValidation()
    {
        var info = new UnioJsonConverter<int, string>(Payloads.Default, "n", "s").CreateTypeInfo();
        Random random = new(0x314159);
        string[] seeds = ["""{"type":"n","value":-32}""", """{"value":"text","type":"s"}""", """{"type":"s","value":null}"""];
        for (int i = 0; i < 2000; i++)
        {
            var bytes = Encoding.UTF8.GetBytes(seeds[i % seeds.Length]);
            int position = random.Next(bytes.Length);
            switch (i % 3)
            {
                case 0: Array.Resize(ref bytes, position); break;
                case 1: bytes[position] = (byte)random.Next(32, 127); break;
                default: bytes = [.. bytes[..position], bytes[position], .. bytes[position..]]; break;
            }

            var expected = Reference(bytes);
            Unio<int, string>? actual;
            try { actual = JsonSerializer.Deserialize(bytes, info); }
            catch (JsonException) { actual = null; }
            Assert.Equal(expected, actual);
        }
    }

    private static Unio<int, string>? Reference(byte[] bytes)
    {
        try
        {
            using var json = JsonDocument.Parse(bytes);
            var root = json.RootElement;
            if (root.ValueKind != JsonValueKind.Object || root.EnumerateObject().Count() != 2 ||
                !root.TryGetProperty("type", out var tag) || tag.ValueKind != JsonValueKind.String ||
                !root.TryGetProperty("value", out var value)) return null;
            return tag.GetString() switch
            {
                "n" when value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int n) => new Unio<int, string>(n),
                "s" when value.ValueKind is JsonValueKind.String or JsonValueKind.Null => new Unio<int, string>(value.GetString()!),
                _ => (Unio<int, string>?)null
            };
        }
        catch (JsonException) { return null; }
    }
}
