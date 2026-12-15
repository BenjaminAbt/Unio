# Wide pipelines

Import `Unio.Extensions` for `FlatMapTn`, `MatchOr` and `MapAll` with 3 through 20 cases. Pass a fallible callback to `value.FlatMapT0(Validate)` that returns the same case list with only T0 replaced. Use `value.MatchOr(() => -1, whenT0: n => n)` for a common fallback. MapAll takes a typed function for every case and evaluates only the active one.

Pass src/Unio.Extensions/WidePipelineExtensions.Generated.cs as the fourth output argument to Unio.CodeGen.
