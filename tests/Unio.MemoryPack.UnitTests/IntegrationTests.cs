// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

using global::MemoryPack;
using Xunit;

namespace Unio.MemoryPack.UnitTests;

public class IntegrationTests
{
    [Fact]
    public void ExplicitEncodingWorksWithUnmanagedUnions()
    {
        foreach (var value in new Unio<int, long>[] { 7, 9L })
        {
            var bytes = UnionBinary.Serialize(value);
            Assert.Equal(value, UnionBinary.Deserialize<int, long>(bytes));
            Assert.Throws<InvalidDataException>(() => UnionBinary.Deserialize<int, long>([.. bytes, 1]));
        }
        Assert.Throws<InvalidDataException>(() => UnionBinary.Deserialize<int, long>([]));
        Assert.Throws<InvalidDataException>(() => UnionBinary.Deserialize<int, long>([3]));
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

        Assert.Throws<InvalidDataException>(() => MemoryPackSerializer.Deserialize<Unio<string, string>>(new byte[] { 2 }));
        Assert.Throws<MemoryPackSerializationException>(() => MemoryPackSerializer.Deserialize<Unio<string, string>>(new byte[] { 1 }));
    }
}
