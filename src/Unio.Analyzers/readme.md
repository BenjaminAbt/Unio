# Unio.Analyzers

![Unio logo](https://raw.githubusercontent.com/BenjaminAbt/Unio/main/res/unio.png)

Optional Roslyn 5.0+ diagnostics for generic unions. Install as a development dependency. All rules default to informational severity. Set individual severities in `.editorconfig`, for example `dotnet_diagnostic.UNIO104.severity = warning`.

| Rule | Review |
| --- | --- |
| UNIO101 | An `AsTn` access where the active slot is uncertain |
| UNIO102 | Reading `Value` on a union with value-type slots |
| UNIO103 | A nested generic union declaration or a compatible `MapTn` result for any supported arity inferred with `var` |
| UNIO104 | Repeated case types |
| UNIO105 | Implicit reference or boxing conversions between case types |
| UNIO106 | A single captured state value in simple `Match` or `Switch` callbacks |
| UNIO107 | A one-argument JSON deserialization call with potentially ambiguous token kinds |
| UNIO108 | Explicit default initialization selecting slot zero |

## Configure pipeline checks

To flag ignored results and missing cancellation tokens during builds, add these entries to `.editorconfig` at the project root.

```ini
[*.cs]
dotnet_diagnostic.UNIO109.severity = warning
dotnet_diagnostic.UNIO110.severity = warning
dotnet_diagnostic.UNIO114.severity = warning
```

UNIO110 checks the operation itself. After an `await`, UNIO109 checks whether the caller used the returned union.

## Control flow

UNIO101 and UNIO102 follow local variables and parameters through branches, early exits and loops. Checks using `IsTn`, `TryGetTn` and comparisons of `Index` with integer constants narrow the possible cases. Assignment and passing a value by `ref` or `out` invalidate a previous check. Fields, ref aliases, captured writes and writes in exception handling regions are treated conservatively. A valid access can still produce a suggestion when its guard is in another method.

## IDE fixes

| Rule | Available change |
| --- | --- |
| UNIO101 | Expand a direct return into a `TryGetTn` check with the same exception on failure. |
| UNIO102 | Replace an explicit cast of `Value` with typed access when the slot and target type are known. |
| UNIO103 | Compose compatible nested results with the matching `FlatMapTn` when Unio.Extensions is available. Review the intended result type. |
| UNIO106 | Pass captured state to static callbacks. Review whether the shared variable can change during execution. |
| UNIO108 | Use `FromT0` for repeated cases when available, or an unambiguous first-slot constructor. |

The IDE checks the edited document for compiler errors before offering a change. UNIO104 and UNIO105 require a choice of domain types. UNIO107 uses common token categories and cannot infer application converters or select a wire contract. These three diagnostics provide guidance only.

The compiler analyzer and IDE code fixes ship as separate assemblies in the same package.

## Usage and performance diagnostics

- UNIO109 — Use the returned union, including after `await`, or explicitly discard it.
- UNIO110 — Await the returned operation or explicitly retain it.
- UNIO111 — Passing this union as a reference type boxes it.
- UNIO112 — Consider passing this wide union by readonly reference.
- UNIO113 — Handle all slots or add a default switch case.
- UNIO114 — Forward the available cancellation token.

The wide argument rule uses eight cases as a review heuristic. UNIO113 covers constant case labels on Index. Explicit default construction can use FromT0 on libraries exposing slot factories. Facts for repeated reads are scoped to a control-flow graph and receiver. Run the `*AnalyzerBenchmarks*` benchmark with 1, 100 and 1,000 guarded reads.
