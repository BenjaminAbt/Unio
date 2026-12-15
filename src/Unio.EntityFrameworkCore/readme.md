# Unio.EntityFrameworkCore

In `OnModelCreating`, use `modelBuilder.Entity<Order>().Property(o => o.Status).HasUnionJson(contract)`. Pass a stable `JsonTypeInfo<T>` from Unio.SystemTextJson. The database column stores text. The comparer serializes on comparison and snapshots the payload deeply. Use deterministic converters and stable discriminator names. Queries over the converted column follow the provider’s string conversion limitations.
