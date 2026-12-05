# Unio.SourceGenerator

Generates named union classes from `[GenerateUnio]`. Install it alongside [Unio](https://www.nuget.org/packages/Unio). The build-time analyzer targets `netstandard2.0` and requires Roslyn 5.0 or later (.NET 10 SDK or later), including for apps targeting .NET 8 or 9.

## Declare a named union

Use a top-level, non-generic partial class with 2–20 distinct case types.

```csharp
using Unio;

[GenerateUnio]
public partial class StringOrInt : UnioBase<string, int>;
```

The generated sealed class inherits the `UnioBase<...>` API and adds typed constructors, conversions where C# permits them, and equality. Use a typed constructor for a case declared as an interface, `dynamic`, or a base type such as `object`.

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

## Diagnostics

| Code | Error |
| --- | --- |
| `UNIO001` | Expected a base type of `UnioBase<...>`. |
| `UNIO002` | The union must have 2–20 cases. |
| `UNIO003` | Case types must be distinct. |
| `UNIO005` | Nested, generic, abstract, static, or file-local classes are unsupported. |
| `UNIO006` | The class must be declared `partial`. |
