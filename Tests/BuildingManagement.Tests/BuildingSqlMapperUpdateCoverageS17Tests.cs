using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// S17 coverage for the update side of <see cref="BuildingSqlMapper.SaveAsync"/>:
/// optimistic concurrency, child-row synchronization (add/update/remove) and duplicate keys.
/// </summary>
public sealed class BuildingSqlMapperUpdateCoverageS17Tests
{
    private static readonly byte[] Token = { 1, 2, 3, 4, 5, 6, 7, 8 };

    private static DbContextOptions<AppDbContext> CreateOptions() =>
        new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase("s17-update-" + Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;

    private static async Task<AppDbContext> SeedAsync()
    {
        var db = new AppDbContext(CreateOptions());
        db.Buildings.Add(new BuildingEntity
        {
            Id = "b1", BuildingNumber = "1", Name = "Old", RowVersion = Token.ToArray()
        });
        db.Floors.AddRange(
            new FloorEntity { BuildingId = "b1", Id = "f1", Label = "Old F1" },
            new FloorEntity { BuildingId = "b1", Id = "f2", Label = "Old F2" });
        db.Apartments.AddRange(
            new ApartmentEntity { BuildingId = "b1", Id = "a1", FloorId = "f1", Number = 1 },
            new ApartmentEntity { BuildingId = "b1", Id = "a2", FloorId = "f1", Number = 2 });
        db.FinancialCategories.AddRange(
            new FinancialCategoryEntity { BuildingId = "b1", Kind = "expense", Id = "c1", Name = "Old" },
            new FinancialCategoryEntity { BuildingId = "b1", Kind = "revenue", Id = "c2", Name = "Gone" });
        await db.SaveChangesAsync();
        return db;
    }

    [Fact]
    public async Task SaveAsync_UpdatesExistingAggregateAndRemovesMissingChildren()
    {
        await using var db = await SeedAsync();
        var src = new Building
        {
            Id = "b1",
            Name = "New",
            RowVersion = Token.ToArray(),
            Floors =
            {
                new Floor { Id = "f1", Label = "New F1", Order = 5 },
                new Floor { Id = "f3", Label = "New F3" }
            },
            Apartments =
            {
                new Apartment { Id = "a1", FloorId = "f1", Number = 1, Owner = "New Owner" },
                new Apartment { Id = "a3", FloorId = "f1", Number = 3 }
            },
            ExpenseCategories = { new FinancialCategory { Id = "c1", Name = "Renamed" } }
        };

        var warnings = await BuildingSqlMapper.SaveAsync(db, src);

        Assert.Empty(warnings);
        var stored = await db.Buildings.SingleAsync();
        Assert.Equal("New", stored.Name);
        Assert.Equal(
            new[] { "f1", "f3" },
            await db.Floors.OrderBy(x => x.Id).Select(x => x.Id).ToListAsync());
        Assert.Equal("New F1", (await db.Floors.SingleAsync(x => x.Id == "f1")).Label);
        Assert.Equal(
            new[] { "a1", "a3" },
            await db.Apartments.OrderBy(x => x.Id).Select(x => x.Id).ToListAsync());
        Assert.Equal("New Owner", (await db.Apartments.SingleAsync(x => x.Id == "a1")).Owner);
        var category = await db.FinancialCategories.SingleAsync();
        Assert.Equal("c1", category.Id);
        Assert.Equal("Renamed", category.Name);
    }

    [Fact]
    public async Task SaveAsync_ReportsDuplicateChildKeysAndKeepsTheFirst()
    {
        await using var db = await SeedAsync();
        var src = new Building
        {
            Id = "b1",
            RowVersion = Token.ToArray(),
            Floors =
            {
                new Floor { Id = "f1", Label = "First" },
                new Floor { Id = "f1", Label = "Second" }
            },
            ExpenseCategories =
            {
                new FinancialCategory { Id = "c1", Name = "First" },
                new FinancialCategory { Id = "c1", Name = "Second" }
            }
        };

        var warnings = await BuildingSqlMapper.SaveAsync(db, src);

        Assert.Equal("First", (await db.Floors.SingleAsync(x => x.Id == "f1")).Label);
        Assert.Equal("First", (await db.FinancialCategories.SingleAsync(x => x.Id == "c1")).Name);
        Assert.Contains(warnings, w => w.StartsWith("floors:", StringComparison.Ordinal));
        Assert.Contains(warnings, w => w.StartsWith("categories:", StringComparison.Ordinal));
    }

    [Fact]
    public async Task SaveAsync_WithStaleRowVersion_Throws()
    {
        await using var db = await SeedAsync();
        var src = new Building
        {
            Id = "b1", Name = "New", RowVersion = new byte[] { 8, 7, 6, 5, 4, 3, 2, 1 }
        };

        var ex = await Assert.ThrowsAsync<DbUpdateConcurrencyException>(
            () => BuildingSqlMapper.SaveAsync(db, src));

        Assert.Contains("changed", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SaveAsync_WithoutRowVersion_Throws()
    {
        await using var db = await SeedAsync();
        var src = new Building { Id = "b1", Name = "New", RowVersion = null };

        var ex = await Assert.ThrowsAsync<DbUpdateConcurrencyException>(
            () => BuildingSqlMapper.SaveAsync(db, src));

        Assert.Contains("missing", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SaveAsync_ThenLoadAsync_RoundTripsTheAggregate()
    {
        await using var db = await SeedAsync();
        var src = new Building
        {
            Id = "b1",
            Name = "Tower",
            RowVersion = Token.ToArray(),
            Floors = { new Floor { Id = "f1", Label = "Ground", Order = 1 } },
            Apartments = { new Apartment { Id = "a1", FloorId = "f1", Number = 7, MonthlyFee = 250.5m, OpenDate = "2025-02-03" } },
            ExpenseCategories = { new FinancialCategory { Id = "c1", Name = "Maintenance" } }
        };

        await BuildingSqlMapper.SaveAsync(db, src);
        var loaded = await BuildingSqlMapper.LoadAsync(db, "b1");

        Assert.NotNull(loaded);
        Assert.Equal("Tower", loaded!.Name);
        Assert.Equal("f1", Assert.Single(loaded.Floors).Id);
        var apartment = Assert.Single(loaded.Apartments);
        Assert.Equal(7, apartment.Number);
        Assert.Equal(250.5m, apartment.MonthlyFee);
        Assert.Equal("2025-02-03", apartment.OpenDate);
        Assert.Equal("c1", Assert.Single(loaded.ExpenseCategories).Id);
    }
}
