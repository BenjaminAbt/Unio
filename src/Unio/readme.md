# Unio

![Unio logo](https://raw.githubusercontent.com/BenjaminAbt/Unio/main/res/unio.png)

Discriminated unions with 2–20 cases for .NET 8, 9, 10, and 11. The generic `readonly struct` stores each case in a typed field.

```csharp
using Unio;

Unio<int, string> result = 42;

string text = result.Match(
    static i => $"Number: {i}",
    static s => s);

if (result.TryGetT0(out int number))
    Console.WriteLine(number);
```

`Match` and `Switch` require one handler per slot. Both offer task-returning overloads and overloads that take state for static callbacks. Typed constructors work on every target, including for interface cases. A default-initialized union selects case 0 and stores its default value.

## C# 15 and .NET 11

C# 15 `switch` expressions and `is` patterns match the stored runtime type. With overlapping case types, put the more specific pattern first. `Match`, `Switch`, and `TryGetTn` dispatch by slot.

```csharp
Unio<int, string?> result = 42;

string text = result switch
{
    int i => $"Number: {i}",
    string s => s,
    null => "No value",
};
```

A stored `null` matches the `null` pattern. `TryGetValue(out Tn)` returns `false` and sets the output to its default when the stored value is null or incompatible with the requested type.

Typed access to a value in its declared case type avoids boxing. Accessing `Value` or matching through a reference type can box value types.

## JSON and Native AOT

On .NET 11, System.Text.Json writes the stored value and uses the JSON token kind to select a case. Payloads that could select multiple cases require a type classifier or converter. Generic unions support source-generated JSON contexts.

The package enables AOT and trimming analyzers and verifies reference AOT metadata on .NET 10 and later. [API reference, migration notes, and native examples](https://github.com/BenjaminAbt/Unio)

## Explicit slot selection

Use `Unio<string, string>.FromT0("ok")` or `Unio<string, string>.FromT1("error")` to select an exact slot. Every arity exposes a factory per case. A null reference keeps its chosen slot.

## Distinguish a stored null from a different slot

Use the Boolean returned by `TryGetTn` to decide whether the slot matched. Both output values below are null.

```csharp
using Unio;

var missing = Unio<string?, string?>.FromT1(null);
Console.WriteLine(missing.Index);              // 1
Console.WriteLine(missing.TryGetT1(out _));    // True
Console.WriteLine(missing.TryGetT0(out _));    // False
```
