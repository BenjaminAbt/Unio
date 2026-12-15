// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Unio.SystemTextJson;
using Xunit;

namespace Unio.EntityFrameworkCore.UnitTests;

[JsonSerializable(typeof(int[]))]
internal partial class Payloads : JsonSerializerContext;

public class IntegrationTests
{
    private sealed class Entry
    {
        public int Id { get; set; }
        public Unio<int[], int[]> Payload { get; set; }
    }

    private sealed class Store : DbContext
    {
        protected override void OnConfiguring(DbContextOptionsBuilder options)
            => options.UseInMemoryDatabase(Guid.NewGuid().ToString());

        protected override void OnModelCreating(ModelBuilder builder)
            => builder.Entity<Entry>().Property(static e => e.Payload)
                .HasUnionJson(new UnioJsonConverter<int[], int[]>(Payloads.Default, "a", "b").CreateTypeInfo());
    }

    [Fact]
    public void MissingConfigurationReportsTheInvalidArgument()
    {
        Assert.Throws<ArgumentNullException>("property", static () => UnionProperties.HasUnionJson<int>(null!, null!));
        var model = new ModelBuilder(new Microsoft.EntityFrameworkCore.Metadata.Conventions.ConventionSet());
        var property = model.Entity<Entry>().Property(static row => row.Payload);
        Assert.Throws<ArgumentNullException>("contract", () => property.HasUnionJson(null!));
    }

    [Fact]
    public void RepeatedCasesRoundTripAndMutationsAreTracked()
    {
        using Store store = new();
        var contract = new UnioJsonConverter<int[], int[]>(Payloads.Default, "a", "b").CreateTypeInfo();
        var payload = JsonSerializer.Deserialize("""{"type":"b","value":[42]}""", contract);
        store.Add(new Entry { Payload = payload });
        store.SaveChanges();
        store.ChangeTracker.Clear();
        var row = store.Set<Entry>().Single();
        Assert.Equal(42, Assert.Single(row.Payload.AsT1));
        Assert.False(store.ChangeTracker.HasChanges());
        row.Payload.AsT1[0] = 9;
        Assert.True(store.ChangeTracker.HasChanges());
        store.SaveChanges();
        store.ChangeTracker.Clear();
        Assert.Equal(9, Assert.Single(store.Set<Entry>().Single().Payload.AsT1));
        var comparer = store.Model.FindEntityType(typeof(Entry))!.FindProperty(nameof(Entry.Payload))!.GetValueComparer()!;
        Assert.Equal(comparer.GetHashCode(payload), comparer.GetHashCode(comparer.Snapshot(payload)!));
    }
}
