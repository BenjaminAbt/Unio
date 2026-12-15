// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

using System.Reflection;
using System.Text.Json.Nodes;
using Unio.SystemTextJson;

namespace Unio.OpenApi;

/// <summary>Builds OpenAPI 3 components from the Unio JSON envelope and declared payload schemas.</summary>
public static class UnionSchemas
{
    /// <summary>Registers a named union using its declared wire labels and a payload schema resolver.</summary>
    public static JsonObject RegisterNamed<T>(this JsonObject schemas, Func<Type, JsonObject> resolve)
    {
        var cases = typeof(T).GetCustomAttributes<UnioCaseAttribute>()
            .ToDictionary(static a => a.Name, a => resolve(a.Type), StringComparer.Ordinal);
        return schemas.RegisterUnion(typeof(T).Name, cases);
    }

    /// <summary>Registers stable case references and returns a reference to the complete union.</summary>
    public static JsonObject RegisterUnion(this JsonObject schemas, string name, IReadOnlyDictionary<string, JsonObject> cases)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (cases.Count is < 2 or > 20) throw new ArgumentOutOfRangeException(nameof(cases));
        if (name.Any(static c => !char.IsAsciiLetterOrDigit(c) && c is not ('_' or '-' or '.')))
            throw new ArgumentException("Expected an OpenAPI component name.", nameof(name));

        JsonObject pending = new();
        JsonArray alternatives = [];
        JsonObject mapping = new();
        foreach (var (label, schema) in cases)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(label, nameof(cases));
            string key = $"{name}_Case{alternatives.Count}";
            string reference = $"#/components/schemas/{key}";
            mapping.Add(label, reference);
            alternatives.Add(new JsonObject { ["$ref"] = reference });
            pending.Add(key, new JsonObject
            {
                ["type"] = "object",
                ["additionalProperties"] = false,
                ["required"] = new JsonArray("type", "value"),
                ["properties"] = new JsonObject
                {
                    ["type"] = new JsonObject { ["type"] = "string", ["enum"] = new JsonArray(label) },
                    ["value"] = schema.DeepClone()
                }
            });
        }

        pending.Add(name, new JsonObject
        {
            ["oneOf"] = alternatives,
            ["discriminator"] = new JsonObject { ["propertyName"] = "type", ["mapping"] = mapping }
        });
        if (pending.Any(pair => schemas.ContainsKey(pair.Key))) throw new InvalidOperationException("Schema name already in use.");
        foreach (var (key, node) in pending) schemas.Add(key, node!.DeepClone());
        return new JsonObject { ["$ref"] = $"#/components/schemas/{name}" };
    }

    /// <summary>Groups declared JSON bodies by HTTP status without changing unrelated responses.</summary>
    public static void AddUnionResponses(this JsonObject responses, params (int Status, string Description, JsonObject Schema)[] cases)
    {
        JsonObject additions = new();
        foreach (var group in cases.GroupBy(static c => c.Status))
        {
            if (group.Key is < 100 or > 599) throw new ArgumentOutOfRangeException(nameof(cases));
            string key = group.Key.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (responses.ContainsKey(key)) throw new InvalidOperationException("Response already configured.");
            JsonNode[] types = group.Select(static c => c.Schema.DeepClone()).ToArray();
            JsonNode body = types.Length == 1 ? types[0] : new JsonObject { ["oneOf"] = new JsonArray(types) };
            additions.Add(key, new JsonObject
            {
                ["description"] = string.Join(" / ", group.Select(static c => c.Description)),
                ["content"] = new JsonObject { ["application/json"] = new JsonObject { ["schema"] = body } }
            });
        }
        foreach (var (key, node) in additions) responses.Add(key, node!.DeepClone());
    }
}
