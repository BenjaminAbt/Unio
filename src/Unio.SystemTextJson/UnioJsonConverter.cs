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

    /// <summary>Legacy hook for converters that consume a materialized payload.</summary>
    protected virtual TUnion ReadCase(string name, JsonElement value)
        => throw new NotSupportedException("Override ReadPayload or ReadCase to read a union.");

    /// <summary>Reads one validated payload. Existing element-based converters still receive a JsonElement.</summary>
    protected virtual TUnion ReadPayload(string name, ref Utf8JsonReader payload)
    {
        using JsonDocument document = JsonDocument.ParseValue(ref payload);
        return ReadCase(name, document.RootElement);
    }

    /// <inheritdoc/>
    public sealed override TUnion Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartObject) throw new JsonException("Expected a union object.");
        string? discriminator = null;
        Utf8JsonReader payload = default;
        // A reader snapshot is a cursor over the same input, including segmented input.
        // Validate both fields before invoking user code, regardless of field order.
        while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
        {
            if (reader.ValueTextEquals("type"u8) && discriminator is null)
            {
                if (!reader.Read() || reader.TokenType != JsonTokenType.String) throw new JsonException("Expected a case name.");
                discriminator = reader.GetString();
            }
            else if (reader.ValueTextEquals("value"u8) && payload.TokenType == JsonTokenType.None)
            {
                if (!reader.Read()) throw new JsonException("Expected a payload.");
                payload = reader;
                if (!reader.TrySkip()) throw new JsonException("Incomplete payload.");
            }
            else
                throw new JsonException("Invalid or duplicate union property.");
        }

        if (reader.TokenType != JsonTokenType.EndObject || discriminator is null || payload.TokenType == JsonTokenType.None)
            throw new JsonException("Expected type and value.");
        return ReadPayload(discriminator, ref payload);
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
