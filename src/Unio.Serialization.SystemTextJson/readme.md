# Unio.Serialization.SystemTextJson

![Unio logo](https://raw.githubusercontent.com/BenjaminAbt/Unio/main/res/unio.png)

Install the package with `dotnet add package Unio.Serialization.SystemTextJson` and import `Unio.SystemTextJson` in your C# code.

Use stable case names when token kinds overlap or when the wire contract must work on .NET 8–11. The package uses explicit JSON metadata and has no reflection fallback.

## Generic unions with 2–20 cases

Supply one unique, nonblank discriminator per slot in declaration order. Names are case-sensitive. Repeated payload types are supported because the converter selects the slot by name.

```csharp
using System.Text.Json;
using System.Text.Json.Serialization;
using Unio;
using Unio.SystemTextJson;

var contract = new UnioJsonConverter<int, long>(Payloads.Default, "small", "large").CreateTypeInfo();
Unio<int, long> number = 7L;
string json = JsonSerializer.Serialize(number, contract);
// {"type":"large","value":7}
Unio<int, long> copy = JsonSerializer.Deserialize(json, contract);

var triple = new UnioJsonConverter<int, long, int>(
    Payloads.Default, "count", "distance", "age").CreateTypeInfo();
var age = JsonSerializer.Deserialize("""{"type":"age","value":7}""", triple);
// age.Index == 2

[JsonSerializable(typeof(int))]
[JsonSerializable(typeof(long))]
internal partial class Payloads : JsonSerializerContext;
```

## Named unions with 2–20 cases

Install `Unio.SourceGenerator` as well. Declare a unique name for every case and put the payload types in the JSON context. The same attributes work on generated classes and readonly structs.

```csharp
[GenerateUnio(typeof(int), typeof(long))]
[UnioCase(typeof(int), "small")]
[UnioCase(typeof(long), "large")]
public readonly partial struct Number;
```

Use `new Number.Converter(Payloads.Default).CreateTypeInfo()` with the same serializer overloads. Reuse the contract across calls. The converter reads either field order and rejects unknown names, extra properties and duplicate or missing fields. A null payload keeps its slot. A null class reference uses the serializer's normal null handling.

The generated converter uses declared payload contracts. Configure any polymorphism on those contracts. Changing a discriminator changes the wire format. The converters are opt-in and leave native .NET 11 union serialization unchanged.

Generic and generated converters validate the envelope using reader snapshots. Both field orders work with UTF-8 input, including segmented input. The converters compare the discriminator directly with `Utf8JsonReader.ValueTextEquals`. Custom converters can override `ReadFromTokens` to do the same. Existing overrides of `ReadPayload` and `ReadCase` continue to work. Run the `*JsonReadBenchmarks*` filter to compare allocation costs.

## Read a UTF-8 envelope with the value first

The converter can encounter `value` before `type`. It selects the second slot by label even though both slots accept the number 7.

```csharp
using System.Text.Json;
using System.Text.Json.Serialization;
using Unio.SystemTextJson;

var contract = new UnioJsonConverter<int, int>(
    Payloads.Default, "low", "high").CreateTypeInfo();
var copy = JsonSerializer.Deserialize("""{"value":7,"type":"high"}"""u8, contract);
Console.WriteLine(copy.Index); // 1

[JsonSerializable(typeof(int))]
internal partial class Payloads : JsonSerializerContext { }
```
