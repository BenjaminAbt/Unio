// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Unio.SystemTextJson;

/// <summary>Assigns a stable, case-sensitive discriminator to a named union case.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, AllowMultiple = true, Inherited = false)]
public sealed class UnioCaseAttribute(Type type, string name) : Attribute
{
    /// <summary>Gets the declared case type.</summary>
    public Type Type { get; } = type;

    /// <summary>Gets the JSON discriminator.</summary>
    public string Name { get; } = name;
}

/// <summary>Reads and writes an explicit type and value envelope using generated payload metadata.</summary>
public abstract class UnioJsonConverter<TUnion>(JsonSerializerContext context) : JsonConverter<TUnion>
{
    /// <summary>Creates a reflection-free contract for use with JsonSerializer overloads.</summary>
    public JsonTypeInfo<TUnion> CreateTypeInfo()
        => JsonMetadataServices.CreateValueInfo<TUnion>(context.Options, this);

    /// <summary>Resolves metadata for the declared case, including null values.</summary>
    protected JsonTypeInfo<T> Metadata<T>() => context.GetTypeInfo(typeof(T)) as JsonTypeInfo<T>
        ?? throw new NotSupportedException($"Add {typeof(T)} to the payload JsonSerializerContext.");

    /// <summary>Dispatches a validated envelope to a typed constructor.</summary>
    protected abstract TUnion ReadCase(string name, JsonElement value);

    /// <inheritdoc/>
    public sealed override TUnion Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        using JsonDocument document = JsonDocument.ParseValue(ref reader);
        if (document.RootElement.ValueKind != JsonValueKind.Object) throw new JsonException("Expected a union object.");
        string? discriminator = null;
        JsonElement payload = default;
        foreach (JsonProperty property in document.RootElement.EnumerateObject())
        {
            if (property.NameEquals("type") && discriminator is null && property.Value.ValueKind == JsonValueKind.String)
                discriminator = property.Value.GetString();
            else if (property.NameEquals("value") && payload.ValueKind == JsonValueKind.Undefined)
                payload = property.Value;
            else
                throw new JsonException("Invalid or duplicate union property.");
        }

        if (discriminator is null || payload.ValueKind == JsonValueKind.Undefined) throw new JsonException("Expected type and value.");
        return ReadCase(discriminator, payload);
    }

    /// <summary>Writes the declared slot using its stable discriminator.</summary>
    protected void WriteCase<T>(Utf8JsonWriter writer, string name, T value)
    {
        writer.WriteStartObject();
        writer.WriteString("type", name);
        writer.WritePropertyName("value");
        JsonSerializer.Serialize(writer, value, Metadata<T>());
        writer.WriteEndObject();
    }
}

// One immutable lookup per reusable converter. Slot names are independent of payload types.
internal sealed class CaseNames
{
    private readonly string[] _names;
    private readonly Dictionary<string, int> _indices;

    internal CaseNames(string[] names)
    {
        _names = names;
        _indices = new Dictionary<string, int>(names.Length, StringComparer.Ordinal);
        for (int index = 0; index < names.Length; index++)
        {
            string label = names[index];
            ArgumentException.ThrowIfNullOrWhiteSpace(label, nameof(names));
            if (!_indices.TryAdd(label, index)) throw new ArgumentException($"Duplicate discriminator '{label}'.", nameof(names));
        }
    }

    internal int IndexOf(string name) => _indices.GetValueOrDefault(name, -1);
    internal string this[int index] => _names[index];
}
