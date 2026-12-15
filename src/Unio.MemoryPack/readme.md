# Unio.MemoryPack

Register `MemoryPackFormatterProvider.Register(new UnionFormatter<int, string>())` once before using `MemoryPackSerializer` with the closed union. The wire format uses a zero-based byte tag followed by the active payload. Both cases must support MemoryPack. Keep the case order stable. Use the explicit `UnionBinary.Serialize(value)` and `UnionBinary.Deserialize<int, long>(bytes)` APIs for a stable tagged format even with fully unmanaged unions. The explicit decoder rejects trailing data.
