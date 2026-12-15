# Unio.SourceGenerator

![Unio logo](https://raw.githubusercontent.com/BenjaminAbt/Unio/main/res/unio.png)

Generates named classes and readonly structs from `[GenerateUnio]`. Install it alongside [Unio](https://www.nuget.org/packages/Unio). The build-time analyzer targets `netstandard2.0` and requires Roslyn 5.0 or later (.NET 10 SDK or later), including for apps targeting .NET 8 or 9.

## Declare a named union

Use a top-level, non-generic partial class with 2–20 distinct case types.

```csharp
using Unio;

[GenerateUnio]
public partial class StringOrInt : UnioBase<string, int>;
```

The generated sealed class inherits the `UnioBase<...>` API and adds typed constructors, conversions where C# permits them, and equality. Use a typed constructor for a case declared as an interface, `dynamic`, or a base type such as `object`.

## Named structs

```csharp
[GenerateUnio(typeof(int), typeof(string))]
public readonly partial struct CountOrError;
```

The generated value type wraps a typed generic union and forwards matching, picking, mapping, formatting and equality. Use `AsUnion()` for generic extensions. A default value selects slot 0. Case types in `typeof` cannot express nullable reference annotations. The generator processes each attributed declaration independently and caches unchanged output.

## C# 15 and .NET 11

The generator marks the class with `[Union]` and defines the cases through `IUnionMembers`. Additional constructors can initialize existing cases. Declare a different case by changing the type arguments to `UnioBase<...>`.

```csharp
StringOrInt value = 42;

string text = value switch
{
    string s => s,
    int i => i.ToString(),
};
```

Type patterns match the stored value. `value is null` also matches a stored null. Use `value == null` to test the class reference. The generator preserves an explicitly supplied `[Union]` attribute and omits the generated attribute below C# 15.

## JSON and Native AOT

Generated union operations support Native AOT and trimming. On .NET 11, System.Text.Json supports C# 15 named unions through reflection or a source-generated context that references the compiled union. A JSON context in the same compilation cannot see union members added by the Unio generator. Use generic `Unio<...>` or a custom converter in that scenario. [JSON behavior and examples](https://github.com/BenjaminAbt/Unio#systemtextjson-net-11)

Install `Unio.Serialization.SystemTextJson` to assign a stable `[UnioCase(typeof(int), "count")]` label to each case. The generator adds a nested `Converter` that accepts a source-generated payload context.

## Diagnostics

| Code | Error |
| --- | --- |
| `UNIO001` | Expected a base type of `UnioBase<...>`. |
| `UNIO002` | The union must have 2–20 cases. |
| `UNIO003` | Case types must be distinct. |
| `UNIO005` | Nested, generic, abstract, static, or file-local classes are unsupported. |
| `UNIO006` | The declaration must be `partial`. |
| `UNIO007` | Supply one unique nonempty JSON discriminator per case. |
| `UNIO008` | Explicit types require a readonly struct and storable, closed, non-recursive cases. |
| `UNIO009` | Explicit aliases are incomplete, invalid, duplicated or collide with another member. |

## Named members

`[GenerateUnio(typeof(int), typeof(string), CaseNames = new[] { "Count", "Message" }, DebuggerDisplay = true)]` on a readonly partial struct generates `FromCount(42)`, `IsCount`, `AsCount`, `TryGetCount(out var n)` and the corresponding Message members. Empty marker structs accept an omitted factory argument. The debugger display shows the slot index.

Without CaseNames the generator uses type names where available and omits conflicting aliases. Explicit names must be valid, unique and collision-free (UNIO009). Wire discriminators are configured separately.

## Call a generated factory

The aliases follow the declared case order. Changing a C# alias leaves separately configured JSON labels intact.

```csharp
using Unio;

var count = CountOrMessage.FromCount(42);
if (count.TryGetCount(out var n))
    Console.WriteLine(n);

[GenerateUnio(typeof(int), typeof(string),
    CaseNames = new[] { "Count", "Message" }, DebuggerDisplay = true)]
internal readonly partial struct CountOrMessage { }
```
