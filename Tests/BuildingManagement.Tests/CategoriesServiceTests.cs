using BuildingManagementMvc.Data;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace BuildingManagement.Tests;

public sealed class CategoriesServiceTests
{
    private readonly DbContextOptions<AppDbContext> _options;
    private readonly CategoriesService _service;
    private readonly BuildingsService _buildings;
    private readonly Mock<IAuditLogger> _audit = new();

    public CategoriesServiceTests()
    {
        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        var factory = new TestDbContextFactory(_options);
        _buildings = new BuildingsService(new BuildingSqlStore(factory, NullLogger<BuildingSqlStore>.Instance),
            NullLogger<BuildingsService>.Instance);
        _audit.Setup(logger => logger.LogAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<object?>(), It.IsAny<string>()))
            .Returns(Task.CompletedTask);
        _service = new CategoriesService(_buildings, _audit.Object);
    }

    [Fact]
    public void GetCategories_OrdersByNameAndFindsById()
    {
        var building = new Building
        {
            Id = "b1",
            ExpenseCategories =
            [
                new FinancialCategory { Id = "b", Name = "B", Order = 1 },
                new FinancialCategory { Id = "a", Name = "A", Order = 1 },
                new FinancialCategory { Id = "first", Name = "Z", Order = 0 }
            ],
            RevenueCategories = [new FinancialCategory { Id = "r1", Name = "Revenue" }]
        };

        Assert.Equal(new[] { "first", "a", "b" }, _service.GetExpenseCategories(building).Select(item => item.Id));
        Assert.Equal("r1", Assert.Single(_service.GetRevenueCategories(building)).Id);
        Assert.Equal("a", _service.FindExpenseCategory(building, "a")!.Id);
        Assert.Null(_service.FindExpenseCategory(building, "missing"));
        Assert.NotNull(_service.FindRevenueCategory(building, "r1"));
        Assert.Null(_service.FindRevenueCategory(building, "missing"));

        building.ExpenseCategories = null!;
        building.RevenueCategories = null!;
        Assert.Empty(_service.GetExpenseCategories(building));
        Assert.Empty(_service.GetRevenueCategories(building));
        Assert.Null(_service.FindExpenseCategory(building, "a"));
        Assert.Null(_service.FindRevenueCategory(building, "r1"));
    }

    [Fact]
    public async Task AddAsync_CreatesCategoriesWithUniqueSlugsAndNormalizedColors()
    {
        await SeedBuildingAsync(new Building { Id = "b1", Name = "Tower" });

        var building = await ReloadAsync();
        var first = await _service.AddAsync(building, isExpense: true, "Water Bill", "123456", "admin");
        building = await ReloadAsync();
        var second = await _service.AddAsync(building, isExpense: true, "Water Bill", "", "admin");
        building = await ReloadAsync();
        var revenue = await _service.AddAsync(building, isExpense: false, "Rent!", "#abcDEF", "admin");
        building = await ReloadAsync();

        Assert.Equal("water-bill", first.Id);
        Assert.Equal("#123456", first.Color);
        Assert.Equal("water-bill-1", second.Id);
        Assert.Equal("#888888", second.Color);
        Assert.Equal("rent", revenue.Id);
        Assert.Equal("#ABCDEF", revenue.Color);
        Assert.Equal(2, building.ExpenseCategories.Count);
        Assert.Single(building.RevenueCategories);
        _audit.Verify(logger => logger.LogAsync("category.expense.add", "b1", It.IsAny<string?>(),
            "admin", "admin", It.IsAny<object?>(), "info"), Times.Exactly(2));
        _audit.Verify(logger => logger.LogAsync("category.revenue.add", "b1", It.IsAny<string?>(),
            "admin", "admin", It.IsAny<object?>(), "info"), Times.Once);
    }

    [Fact]
    public async Task UpdateAsync_UpdatesAnExistingCategory()
    {
        await SeedBuildingAsync(new Building
        {
            Id = "b1",
            ExpenseCategories = [new FinancialCategory { Id = "water", Name = "Water", Color = "#111111", Active = true }]
        });
        var building = await ReloadAsync();

        var updated = await _service.UpdateAsync(building, true, "water", " Water 2 ", "ff0000", false, "admin");
        var missing = await _service.UpdateAsync(building, true, "missing", "X", "", true, "admin");

        Assert.True(updated);
        Assert.False(missing);
        var category = Assert.Single(building.ExpenseCategories);
        Assert.Equal("Water 2", category.Name);
        Assert.Equal("#FF0000", category.Color);
        Assert.False(category.Active);
        _audit.Verify(logger => logger.LogAsync("category.expense.update", "b1", It.IsAny<string?>(),
            "admin", "admin", It.IsAny<object?>(), "warning"), Times.Once);
    }

    [Fact]
    public async Task DeleteAsync_RemovesUnusedAndDeactivatesUsedCategories()
    {
        await SeedBuildingAsync(new Building
        {
            Id = "b1",
            ExpenseCategories =
            [
                new FinancialCategory { Id = "unused", Name = "Unused" },
                new FinancialCategory { Id = "used", Name = "Used" }
            ],
            Months = new Dictionary<string, MonthData>
            {
                ["2026-12"] = new()
                {
                    Expenses = [new Expense { Id = "e1", CategoryId = "used" }],
                    Revenues = [new Revenue { Id = "r1", CategoryId = "used" }]
                }
            }
        });
        var building = await ReloadAsync();
        // The mapper does not reload retired monthly aggregates, so attach the
        // referencing expense to the in-memory aggregate to exercise deactivation.
        building.Months["2026-12"] = new MonthData
        {
            Expenses = [new Expense { Id = "e1", CategoryId = "used" }],
            Revenues = [new Revenue { Id = "r1", CategoryId = "used" }]
        };

        Assert.False(await _service.DeleteAsync(building, true, "missing", "admin"));
        Assert.True(await _service.DeleteAsync(building, true, "used", "admin"));
        building = await ReloadAsync();
        Assert.True(await _service.DeleteAsync(building, true, "unused", "admin"));
        building = await ReloadAsync();
        Assert.False(await _service.DeleteAsync(building, false, "missing", "admin"));

        Assert.False(building.ExpenseCategories.Single(item => item.Id == "used").Active);
        Assert.DoesNotContain(building.ExpenseCategories, item => item.Id == "unused");
        _audit.Verify(logger => logger.LogAsync("category.expense.deactivate", "b1", It.IsAny<string?>(),
            It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<object?>(), "warning"), Times.Once);
        _audit.Verify(logger => logger.LogAsync("category.expense.delete", "b1", It.IsAny<string?>(),
            It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<object?>(), "critical"), Times.Once);
    }

    [Fact]
    public async Task ReorderAsync_AppliesTheRequestedOrder()
    {
        await SeedBuildingAsync(new Building
        {
            Id = "b1",
            ExpenseCategories =
            [
                new FinancialCategory { Id = "a", Order = 0 },
                new FinancialCategory { Id = "b", Order = 1 }
            ]
        });
        var building = await ReloadAsync();

        await _service.ReorderAsync(building, true, new List<string> { "b", "missing", "a" }, "admin");

        Assert.Equal(0, building.ExpenseCategories.Single(item => item.Id == "b").Order);
        Assert.Equal(2, building.ExpenseCategories.Single(item => item.Id == "a").Order);
        _audit.Verify(logger => logger.LogAsync("category.expense.reorder", "b1", It.IsAny<string?>(),
            "admin", "admin", It.IsAny<object?>(), "info"), Times.Once);

        building.ExpenseCategories = null!;
        await _service.ReorderAsync(building, true, new List<string> { "a" }, "admin");
    }

    private async Task SeedBuildingAsync(Building building)
    {
        await _buildings.SaveFullAsync(building);
        // SQL Server generates rowversion values; the in-memory provider does not,
        // so stamp one to exercise the aggregate concurrency checks.
        await using var db = new AppDbContext(_options);
        var entity = await db.Buildings.SingleAsync(item => item.Id == building.Id);
        entity.RowVersion = new byte[8];
        await db.SaveChangesAsync();
    }

    private async Task<Building> ReloadAsync() =>
        await _buildings.GetByIdAsync("b1") ?? throw new InvalidOperationException("building-not-found");

    private sealed class TestDbContextFactory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(new AppDbContext(options));
    }
}
