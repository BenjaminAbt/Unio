// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

using global::MemoryPack;

namespace Unio.MemoryPack;

/// <summary>Encodes one byte of case identity followed by the active MemoryPack payload.</summary>
public sealed class UnionFormatter<T0, T1> : MemoryPackFormatter<Unio<T0, T1>>
{
    /// <summary>Creates a formatter for unions with managed references.</summary>
    public UnionFormatter()
    {
        if (!System.Runtime.CompilerServices.RuntimeHelpers.IsReferenceOrContainsReferences<Unio<T0, T1>>())
            throw new NotSupportedException("MemoryPack bypasses formatters for unmanaged unions. Use UnionBinary instead.");
    }

    /// <inheritdoc/>
    public override void Serialize<TBufferWriter>(ref MemoryPackWriter<TBufferWriter> writer, scoped ref Unio<T0, T1> value)
    {
        writer.WriteUnmanaged((byte)value.Index);
        if (value.IsT0) writer.WriteValue(value.AsT0);
        else writer.WriteValue(value.AsT1);
    }

    /// <inheritdoc/>
    public override void Deserialize(ref MemoryPackReader reader, scoped ref Unio<T0, T1> value)
    {
        reader.ReadUnmanaged(out byte tag);
        value = tag switch
        {
            0 => new Unio<T0, T1>(reader.ReadValue<T0>()!),
            1 => new Unio<T0, T1>(reader.ReadValue<T1>()!),
            _ => throw new InvalidDataException("Unknown union tag.")
        };
    }
}

/// <summary>Explicit tagged encoding, including for unions containing only unmanaged values.</summary>
public static class UnionBinary
{
    /// <summary>Serializes only the selected case, independent of global formatter registration.</summary>
    public static byte[] Serialize<T0, T1>(Unio<T0, T1> value)
    {
        if (value.Index is not (0 or 1)) throw new InvalidDataException("Unknown union tag.");
        System.Buffers.ArrayBufferWriter<byte> buffer = new();
        buffer.GetSpan(1)[0] = (byte)value.Index;
        buffer.Advance(1);
        if (value.IsT0) MemoryPackSerializer.Serialize(buffer, value.AsT0);
        else MemoryPackSerializer.Serialize(buffer, value.AsT1);
        return buffer.WrittenSpan.ToArray();
    }

    /// <summary>Reads exactly one tagged union, rejecting unknown tags and trailing data.</summary>
    public static Unio<T0, T1> Deserialize<T0, T1>(ReadOnlySpan<byte> data)
    {
        if (data.IsEmpty) throw new InvalidDataException("Missing union tag.");
        return data[0] switch
        {
            0 => new Unio<T0, T1>(Read<T0>(data[1..])),
            1 => new Unio<T0, T1>(Read<T1>(data[1..])),
            _ => throw new InvalidDataException("Unknown union tag.")
        };
    }

    private static T Read<T>(ReadOnlySpan<byte> data)
    {
        T? value = default;
        if (MemoryPackSerializer.Deserialize(data, ref value) != data.Length)
            throw new InvalidDataException("Unexpected trailing data.");
        return value!;
    }
}
