// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Unio.EntityFrameworkCore;

/// <summary>Persists the configured discriminated JSON contract in a string column.</summary>
public static class UnionProperties
{
    /// <summary>Registers a converter and a deep snapshot comparer for typed and named union properties.</summary>
    public static PropertyBuilder<T> HasUnionJson<T>(this PropertyBuilder<T> property, JsonTypeInfo<T> contract)
    {
        ArgumentNullException.ThrowIfNull(property);
        ArgumentNullException.ThrowIfNull(contract);
        var converter = new ValueConverter<T, string>(
            value => JsonSerializer.Serialize(value, contract),
            json => JsonSerializer.Deserialize(json, contract)!);
        var comparer = new ValueComparer<T>(
            (left, right) => string.Equals(JsonSerializer.Serialize(left!, contract), JsonSerializer.Serialize(right!, contract), StringComparison.Ordinal),
            value => StringComparer.Ordinal.GetHashCode(JsonSerializer.Serialize(value, contract)),
            value => JsonSerializer.Deserialize(JsonSerializer.Serialize(value, contract), contract)!);
        return property.HasConversion(converter, comparer);
    }
}
