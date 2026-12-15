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

/// <summary>Explicit discriminator converter for a generic two-case union.</summary>
public sealed class UnioJsonConverter<T0, T1> : UnioJsonConverter<Unio<T0, T1>>
{
    private readonly string _first;
    private readonly string _second;

    /// <summary>Uses the supplied case names and source-generated payload context.</summary>
    public UnioJsonConverter(JsonSerializerContext context, string first, string second) : base(context)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(first);
        ArgumentException.ThrowIfNullOrWhiteSpace(second);
        if (string.Equals(first, second, StringComparison.Ordinal)) throw new ArgumentException("Duplicate discriminator.", nameof(second));
        _first = first;
        _second = second;
    }

    /// <inheritdoc/>
    protected override Unio<T0, T1> ReadCase(string name, JsonElement value)
    {
        if (string.Equals(name, _first, StringComparison.Ordinal)) return new Unio<T0, T1>(value.Deserialize(Metadata<T0>())!);
        if (string.Equals(name, _second, StringComparison.Ordinal)) return new Unio<T0, T1>(value.Deserialize(Metadata<T1>())!);
        throw new JsonException("Unknown discriminator.");
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, Unio<T0, T1> value, JsonSerializerOptions options)
    {
        if (value.IsT0) WriteCase(writer, _first, value.AsT0);
        else WriteCase(writer, _second, value.AsT1);
    }
}
