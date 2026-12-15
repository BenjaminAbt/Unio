# Unio.Testing

Import `Unio.Testing` in a test. Use `result.RequireT0()` or `result.RequireT1()` to obtain a typed payload. `UnionAssert.RequireEqual("ok", result.RequireT0(), StringComparer.OrdinalIgnoreCase)` can use a custom payload comparer. Failure messages omit payload values.
