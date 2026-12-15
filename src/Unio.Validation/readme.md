# Unio.Validation

Use `input.ValidateAll<T, Error>(CheckName, CheckRange)` to evaluate every rule against the original input. Each rule returns `Unio<T, Error>`. The first case of the result contains the original input when all rules pass. The second case contains all errors in declaration order. Use `results.Collect()` to validate an existing batch. A stored null remains a valid error.
