// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

using System.Text.Json.Nodes;
using Unio.SystemTextJson;
using Xunit;

namespace Unio.OpenApi.UnitTests;

[UnioCase(typeof(int), "small")]
[UnioCase(typeof(long), "large")]
internal sealed class Amount;

public class IntegrationTests
{
    [Fact]
    public void SameTokenKindsUseDifferentWireNames()
    {
        JsonObject schemas = new();
        JsonObject schema = new() { ["type"] = "integer" };
        var reference = schemas.RegisterNamed<Amount>(_ => schema);
        Assert.Equal("#/components/schemas/Amount", reference["$ref"]!.GetValue<string>());
        Assert.Equal(2, schemas["Amount"]!["oneOf"]!.AsArray().Count);
        Assert.Equal("#/components/schemas/Amount_Case0", schemas["Amount"]!["discriminator"]!["mapping"]!["small"]!.GetValue<string>());
        Assert.Equal("small", schemas["Amount_Case0"]!["properties"]!["type"]!["enum"]![0]!.GetValue<string>());
        Assert.Null(schema.Parent);
        var expected = JsonNode.Parse("""
            {
              "type":"object", "additionalProperties":false,
              "required":["type","value"],
              "properties":{"type":{"type":"string","enum":["small"]},"value":{"type":"integer"}}
            }
            """);
        Assert.True(JsonNode.DeepEquals(expected, schemas["Amount_Case0"]));
        Assert.Equal("#/components/schemas/Amount_Case1", schemas["Amount"]!["oneOf"]![1]!["$ref"]!.GetValue<string>());
        Assert.Equal("type", schemas["Amount"]!["discriminator"]!["propertyName"]!.GetValue<string>());
        Assert.Throws<InvalidOperationException>(() => schemas.RegisterNamed<Amount>(_ => schema));
        JsonObject partial = new() { ["Amount_Case1"] = new JsonObject() };
        Assert.Equal("Schema name already in use.", Assert.Throws<InvalidOperationException>(() => partial.RegisterNamed<Amount>(_ => schema)).Message);
        Assert.Single(partial);
        Dictionary<string, JsonObject> invalid = new(StringComparer.Ordinal) { [" "] = schema, ["b"] = schema };
        Assert.Throws<ArgumentException>("cases", () => schemas.RegisterUnion("Other", invalid));
        Assert.Throws<ArgumentException>("name", () => schemas.RegisterUnion(string.Empty, invalid));
        var cases = new Dictionary<string, JsonObject>(StringComparer.Ordinal);
        Assert.Throws<ArgumentOutOfRangeException>(() => schemas.RegisterUnion("A", cases));
        for (int i = 0; i < 21; i++) cases.Add($"x{i}", schema);
        Assert.Throws<ArgumentOutOfRangeException>(() => schemas.RegisterUnion("A", cases));
        cases.Remove("x0");
        Assert.StartsWith("Expected an OpenAPI component name.", Assert.Throws<ArgumentException>(() => schemas.RegisterUnion("A/", cases)).Message, StringComparison.Ordinal);
        schemas.RegisterUnion("A-_._", cases);
    }

    [Fact]
    public void IdenticalOrOverlappingResponsesRemainValid()
    {
        JsonObject integer = new() { ["type"] = "integer" };
        JsonObject responses = new();
        responses.AddUnionResponses((200, "First", integer), (200, "Second", integer.DeepClone().AsObject()));
        Assert.True(JsonNode.DeepEquals(integer, responses["200"]!["content"]!["application/json"]!["schema"]));
        Assert.Equal("First / Second", responses["200"]!["description"]!.GetValue<string>());
        Assert.Null(integer.Parent);

        foreach (var alternative in new JsonObject[]
        {
            new() { ["type"] = "number" }, new() { ["type"] = "string", ["nullable"] = true },
            new() { ["$ref"] = "#/components/schemas/B" }, new() { ["type"] = 1 },
            new() { ["type"] = "null" }, new() { ["type"] = "integer", ["minimum"] = 0 }
        })
        {
            JsonObject other = new();
            other.AddUnionResponses((200, "A", integer), (200, "B", alternative));
            Assert.Equal(2, other["200"]!["content"]!["application/json"]!["schema"]!["anyOf"]!.AsArray().Count);
        }
        responses.AddUnionResponses((201, "A", new() { ["type"] = "boolean" }),
            (201, "B", new() { ["type"] = "object" }), (201, "C", new() { ["type"] = "array" }), (201, "D", new() { ["type"] = "number" }));
        Assert.Equal(4, responses["201"]!["content"]!["application/json"]!["schema"]!["oneOf"]!.AsArray().Count);
    }

    [Fact]
    public void MultipleBodiesPerStatus()
    {
        JsonObject responses = new();
        JsonObject schema = new() { ["type"] = "integer" };
        responses.AddUnionResponses((200,"ok",schema), (400,"invalid",schema), (400,"empty",new JsonObject { ["type"] = "string" }));
        Assert.Equal(2, responses["400"]!["content"]!["application/json"]!["schema"]!["oneOf"]!.AsArray().Count);
        Assert.Equal("integer", responses["200"]!["content"]!["application/json"]!["schema"]!["type"]!.GetValue<string>());
        Assert.Equal("Response already configured.", Assert.Throws<InvalidOperationException>(() => responses.AddUnionResponses((201,"new",schema),(200,"duplicate",schema))).Message);
        responses.AddUnionResponses((100, "continue", schema), (599, "error", schema));
        Assert.True(responses.ContainsKey("100"));
        Assert.True(responses.ContainsKey("599"));
        Assert.False(responses.ContainsKey("201"));
        Assert.Throws<ArgumentOutOfRangeException>(() => responses.AddUnionResponses((99,"bad",schema)));
        Assert.Throws<ArgumentOutOfRangeException>(() => responses.AddUnionResponses((600,"bad",schema)));
    }
}
