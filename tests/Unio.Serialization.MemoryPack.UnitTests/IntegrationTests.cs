// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

using global::MemoryPack;
using Xunit;

namespace Unio.MemoryPack.UnitTests;

public class IntegrationTests
{
    [Fact]
    public void UnmanagedUnionsRequireTheCheckedWireFormat()
    {
        Assert.Equal("MemoryPack bypasses formatters for unmanaged unions. Use UnionBinary instead.", Assert.Throws<NotSupportedException>(static () => new UnionFormatter<int, long>()).Message);
        Unio<int, long> source = 9L;
        var raw = MemoryPackSerializer.Serialize(source);
        raw[0] = 42;
        var invalid = MemoryPackSerializer.Deserialize<Unio<int, long>>(raw);
        Assert.Equal("Unknown union tag.", Assert.Throws<InvalidDataException>(() => UnionBinary.Serialize(invalid)).Message);
        Assert.Equal("Unknown union tag.", Assert.Throws<InvalidDataException>(() => UnionBinary.Deserialize<int, long>(raw)).Message);
        var tagged = UnionBinary.Serialize(source);
        Assert.Equal(1 + sizeof(long), tagged.Length);
        Assert.Equal(source, UnionBinary.Deserialize<int, long>(tagged));
    }

    [Fact]
    public void ExplicitEncodingWorksWithUnmanagedUnions()
    {
        foreach (var value in new Unio<int, long>[] { 7, 9L })
        {
            var bytes = UnionBinary.Serialize(value);
            Assert.Equal(value, UnionBinary.Deserialize<int, long>(bytes));
            Assert.Equal("Unexpected trailing data.", Assert.Throws<InvalidDataException>(() => UnionBinary.Deserialize<int, long>([.. bytes, 1])).Message);
        }
        Assert.Equal("Missing union tag.", Assert.Throws<InvalidDataException>(() => UnionBinary.Deserialize<int, long>([])).Message);
        Assert.Equal("Unknown union tag.", Assert.Throws<InvalidDataException>(() => UnionBinary.Deserialize<int, long>([3])).Message);
    }

    [Fact]
    public void RepeatedAndNullablePayloadsRoundTrip()
    {
        MemoryPackFormatterProvider.Register(new UnionFormatter<string?, string?>());
        foreach (byte tag in new byte[] { 0, 1 })
        {
            foreach (string? payload in new[] { "hello", null })
            {
                byte[] bytes = [tag, .. MemoryPackSerializer.Serialize(payload)];
                var result = MemoryPackSerializer.Deserialize<Unio<string?, string?>>(bytes);
                Assert.Equal(tag, result.Index);
                Assert.Equal(payload, result.Value);
                Assert.Equal(bytes, MemoryPackSerializer.Serialize(result));
            }
        }

        Assert.Equal("Unknown union tag.", Assert.Throws<InvalidDataException>(() => MemoryPackSerializer.Deserialize<Unio<string, string>>(new byte[] { 2 })).Message);
        Assert.Throws<MemoryPackSerializationException>(() => MemoryPackSerializer.Deserialize<Unio<string, string>>(new byte[] { 1 }));
    }
}
