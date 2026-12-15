# Unio.Analyzers

Optional Roslyn 5.0+ diagnostics for generic unions. Install as a development dependency. All rules default to informational severity. Set individual severities in `.editorconfig`, for example `dotnet_diagnostic.UNIO104.severity = warning`.

| Rule | Review |
| --- | --- |
| UNIO101 | An `AsTn` access without an immediately enclosing positive `IsTn` guard |
| UNIO102 | Reading `Value` on a union with value-type slots |
| UNIO103 | A nested generic union declaration |
| UNIO104 | Repeated case types |
| UNIO105 | Implicit reference or boxing conversions between case types |
| UNIO106 | A single captured state value in simple `Match` or `Switch` callbacks |
| UNIO107 | A one-argument JSON deserialization call with potentially ambiguous token kinds |
| UNIO108 | Explicit default initialization selecting slot zero |

UNIO101 checks local syntax and can also flag code validated by earlier returns. UNIO107 uses common token categories and cannot infer application converters. Review these as suggestions.

The included IDE fix for UNIO106 passes the captured value to static callbacks. It skips explicit generic method syntax and parameter name collisions. Review the change when a shared variable can change during callback execution. The compiler analyzer and IDE code fix ship as separate assemblies in the same package.
