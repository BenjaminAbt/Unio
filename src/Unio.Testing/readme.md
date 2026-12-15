# Unio.Testing

![Unio logo](https://raw.githubusercontent.com/BenjaminAbt/Unio/main/res/unio.png)

Import `Unio.Testing` in a test. Use `result.RequireT0()` or `result.RequireT1()` to obtain a typed payload. `UnionAssert.RequireEqual("ok", result.RequireT0(), StringComparer.OrdinalIgnoreCase)` can use a custom payload comparer. Failure messages omit payload values.

## Check the slot before the payload

For a two-case union, `RequireT1` succeeds even if the second slot contains null. A wrong slot or unequal payload throws `InvalidOperationException`. No test framework adapter is required.

```csharp
using Unio;
using Unio.Testing;

var result = Unio<string?, string?>.FromT1(null);
UnionAssert.RequireEqual<string?>(null, result.RequireT1());
```
