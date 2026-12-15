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
        Assert.Throws<InvalidOperationException>(() => schemas.RegisterNamed<Amount>(_ => schema));
        var cases = new Dictionary<string, JsonObject>(StringComparer.Ordinal);
        Assert.Throws<ArgumentOutOfRangeException>(() => schemas.RegisterUnion("A", cases));
        for (int i = 0; i < 21; i++) cases.Add($"x{i}", schema);
        Assert.Throws<ArgumentOutOfRangeException>(() => schemas.RegisterUnion("A", cases));
        cases.Remove("x0");
        Assert.Throws<ArgumentException>(() => schemas.RegisterUnion("A/", cases));
        schemas.RegisterUnion("A-_._", cases);
    }

    [Fact]
    public void MultipleBodiesPerStatus()
    {
        JsonObject responses = new();
        JsonObject schema = new() { ["type"] = "integer" };
        responses.AddUnionResponses((200,"ok",schema), (400,"invalid",schema), (400,"empty",new JsonObject { ["type"] = "string" }));
        Assert.Equal(2, responses["400"]!["content"]!["application/json"]!["schema"]!["oneOf"]!.AsArray().Count);
        Assert.Equal("integer", responses["200"]!["content"]!["application/json"]!["schema"]!["type"]!.GetValue<string>());
        Assert.Throws<InvalidOperationException>(() => responses.AddUnionResponses((201,"new",schema),(200,"duplicate",schema)));
        Assert.False(responses.ContainsKey("201"));
        Assert.Throws<ArgumentOutOfRangeException>(() => responses.AddUnionResponses((99,"bad",schema)));
        Assert.Throws<ArgumentOutOfRangeException>(() => responses.AddUnionResponses((600,"bad",schema)));
    }
}
