# Unio.Extensions.Validations

![Unio logo](https://raw.githubusercontent.com/BenjaminAbt/Unio/main/res/unio.png)

Install the package with `dotnet add package Unio.Extensions.Validations` and import `Unio.Validation` in your C# code.

Use `input.ValidateAll<T, Error>(CheckName, CheckRange)` to evaluate every rule against the original input. Each rule returns `Unio<T, Error>`. The first case of the result contains the original input when all rules pass. The second case contains all errors in declaration order. Use `results.Collect()` to validate an existing batch. A stored null remains a valid error.

## Report two failures in one pass

Both rules see the original number. Returning a different success value from one rule would leave the input to the next rule unchanged.

```csharp
using Unio;
using Unio.Validation;

var checkedNumber = (-3).ValidateAll<int, string>(
    static n => n >= 0 ? n : "negative",
    static n => n % 2 == 0 ? n : "odd");

if (checkedNumber.TryGetT1(out var errors))
    Console.WriteLine(string.Join(", ", errors)); // negative, odd
```
