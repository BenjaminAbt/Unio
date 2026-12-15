# Unio.Persistence.EntityFrameworkCore

![Unio logo](https://raw.githubusercontent.com/BenjaminAbt/Unio/main/res/unio.png)

Install the package with `dotnet add package Unio.Persistence.EntityFrameworkCore` and import `Unio.EntityFrameworkCore` in your C# code.

In `OnModelCreating`, use `modelBuilder.Entity<Order>().Property(o => o.Status).HasUnionJson(contract)`. Pass a stable `JsonTypeInfo<T>` from `Unio.Serialization.SystemTextJson`. The database column stores text. The comparer serializes on comparison and snapshots the payload deeply. Use deterministic converters and stable discriminator names. Queries over the converted column follow the provider’s string conversion limitations.

## Preserve the case in a text column

With two string cases, the JSON discriminator distinguishes a pending order from a shipped order even when both contain the same text. Configure the database provider separately.

```csharp
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Unio;
using Unio.EntityFrameworkCore;
using Unio.SystemTextJson;

namespace Store;

public class Order
{
    public int Id { get; set; }
    public Unio<string, string> Status { get; set; }
}

public class Orders : DbContext
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var contract = new UnioJsonConverter<string, string>(
            Payloads.Default, "pending", "shipped").CreateTypeInfo();
        modelBuilder.Entity<Order>().Property(o => o.Status).HasUnionJson(contract);
    }
}

[JsonSerializable(typeof(string))]
internal partial class Payloads : JsonSerializerContext { }
```
