# Unio.Serialization.MemoryPack

![Unio logo](https://raw.githubusercontent.com/BenjaminAbt/Unio/main/res/unio.png)

Install the package with `dotnet add package Unio.Serialization.MemoryPack` and import `Unio.MemoryPack` in your C# code.

Use `UnionBinary.Serialize(value)` and `UnionBinary.Deserialize<int, long>(bytes)` for a stable zero-based byte tag followed by the active payload. Both cases must support MemoryPack. Keep the case order stable. The decoder rejects unknown tags and trailing data.

For unions containing managed references you can also register `MemoryPackFormatterProvider.Register(new UnionFormatter<int, string>())` once before using `MemoryPackSerializer` with that closed union.

**Unmanaged unions require UnionBinary.** MemoryPack copies the raw structure for types such as `Unio<int, long>`, bypassing formatter registration and tag validation. The formatter constructor rejects this configuration. Direct calls to the external serializer can still produce invalid slot indices. Raw structure data is incompatible with the tagged wire format.

## Round-trip repeated types

For this two-case union the first byte selects the slot. The integer alone cannot distinguish the two outcomes.

```csharp
using Unio;
using Unio.MemoryPack;

var original = Unio<int, int>.FromT1(42);
byte[] bytes = UnionBinary.Serialize(original);
var copy = UnionBinary.Deserialize<int, int>(bytes);
Console.WriteLine(copy.Index); // 1
```
