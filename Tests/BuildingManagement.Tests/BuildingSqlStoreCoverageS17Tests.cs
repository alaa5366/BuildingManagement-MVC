using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// S17 coverage for <see cref="BuildingSqlStore"/>: aggregate reads, paged summaries,
/// save/delete logging and building-settings persistence.
/// </summary>
public sealed class BuildingSqlStoreCoverageS17Tests
{
    private static IDbContextFactory<AppDbContext> CreateFactory()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase("s17-store-" + Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        return new TestDbContextFactory(options);
    }

    private static BuildingSqlStore CreateStore(
        IDbContextFactory<AppDbContext> factory, ILogger<BuildingSqlStore>? logger = null) =>
        new(factory, logger ?? NullLogger<BuildingSqlStore>.Instance);

    [Fact]
    public async Task GetByIdAsync_ReturnsMatchingBuildingOrNull()
    {
        var store = CreateStore(CreateFactory());
        await store.SaveFullAsync(new Building { Id = "b1", Name = "Tower", BuildingNumber = "1" });

        var found = await store.GetByIdAsync("b1");

        Assert.NotNull(found);
        Assert.Equal("Tower", found!.Name);
        Assert.Null(await store.GetByIdAsync("missing"));
    }

    [Fact]
    public async Task GetAllAsync_ReturnsBuildingsOrderedByNumber()
    {
        var store = CreateStore(CreateFactory());
        await store.SaveFullAsync(new Building { Id = "b2", Name = "Second", BuildingNumber = "2" });
        await store.SaveFullAsync(new Building { Id = "b1", Name = "First", BuildingNumber = "1" });

        var all = await store.GetAllAsync();

        Assert.Equal(new[] { "b1", "b2" }, all.Select(x => x.Id));
    }

    [Fact]
    public async Task GetSummariesAsync_ProjectsIdentityFieldsOnly()
    {
        var store = CreateStore(CreateFactory());
        await store.SaveFullAsync(new Building { Id = "b1", Name = "Tower", BuildingNumber = "B-1" });

        var summary = Assert.Single(await store.GetSummariesAsync());

        Assert.Equal("b1", summary.Id);
        Assert.Equal("Tower", summary.Name);
        Assert.Equal("B-1", summary.BuildingNumber);
        Assert.Empty(summary.Floors);
        Assert.Empty(summary.Apartments);
    }

    [Fact]
    public async Task GetSummariesWithCountsAsync_IncludesApartmentAndFloorCounts()
    {
        var store = CreateStore(CreateFactory());
        await store.SaveFullAsync(new Building
        {
            Id = "b1",
            Name = "Tower",
            BuildingNumber = "1",
            Floors = { new Floor { Id = "f1" }, new Floor { Id = "f2" } },
            Apartments =
            {
                new Apartment { Id = "a1", FloorId = "f1", Number = 1 },
                new Apartment { Id = "a2", FloorId = "f1", Number = 2 },
                new Apartment { Id = "a3", FloorId = "f2", Number = 3 }
            }
        });

        var summary = Assert.Single(await store.GetSummariesWithCountsAsync());

        Assert.Equal(2, summary.FloorsCount);
        Assert.Equal(3, summary.ApartmentsCount);
    }

    [Fact]
    public async Task GetSummariesPagedAsync_ClampsPageAndPageSize()
    {
        var store = CreateStore(CreateFactory());
        for (var i = 1; i <= 3; i++)
        {
            await store.SaveFullAsync(new Building
            {
                Id = $"b{i}",
                Name = $"Building {i}",
                BuildingNumber = i.ToString(),
                Floors = { new Floor { Id = $"b{i}-f1" } },
                Apartments = { new Apartment { Id = $"b{i}-a1", FloorId = $"b{i}-f1", Number = 1 } }
            });
        }

        var clampedLow = await store.GetSummariesPagedAsync(0, 0);
        Assert.Equal(1, clampedLow.CurrentPage);
        Assert.Equal(1, clampedLow.PageSize);
        Assert.Single(clampedLow.Items);
        Assert.Equal(3, clampedLow.TotalItems);

        var secondPage = await store.GetSummariesPagedAsync(2, 2);
        Assert.Equal(2, secondPage.CurrentPage);
        Assert.Equal(2, secondPage.PageSize);
        var last = Assert.Single(secondPage.Items);
        Assert.Equal("b3", last.Id);
        Assert.Equal(1, last.FloorsCount);
        Assert.Equal(1, last.ApartmentsCount);

        var beyondLastPage = await store.GetSummariesPagedAsync(99, 500);
        Assert.Equal(1, beyondLastPage.CurrentPage);
        Assert.Equal(200, beyondLastPage.PageSize);
        Assert.Equal(3, beyondLastPage.Items.Count);
    }

    [Fact]
    public async Task GetSummariesPagedAsync_OnEmptyDatabase_ReturnsFirstPage()
    {
        var paged = await CreateStore(CreateFactory()).GetSummariesPagedAsync(5, 10);

        Assert.Equal(1, paged.CurrentPage);
        Assert.Empty(paged.Items);
        Assert.Equal(0, paged.TotalItems);
    }

    [Fact]
    public async Task FindBuildingIdByApartmentAsync_ReturnsOwningBuildingOrNull()
    {
        var store = CreateStore(CreateFactory());
        await store.SaveFullAsync(new Building
        {
            Id = "b1",
            Floors = { new Floor { Id = "f1" } },
            Apartments = { new Apartment { Id = "a1", FloorId = "f1", Number = 1 } }
        });

        Assert.Equal("b1", await store.FindBuildingIdByApartmentAsync("a1"));
        Assert.Null(await store.FindBuildingIdByApartmentAsync("missing"));
    }

    [Fact]
    public async Task SaveFullAsync_PersistsAggregateAndLogsWarnings()
    {
        var factory = CreateFactory();
        var logger = new CapturingLogger<BuildingSqlStore>();
        var store = CreateStore(factory, logger);

        await store.SaveFullAsync(new Building { Id = "b1", Name = "Tower", AdminUids = { "uid" } });

        await using var db = await factory.CreateDbContextAsync();
        Assert.Equal("Tower", (await db.Buildings.SingleAsync()).Name);
        Assert.Contains(logger.Entries, e =>
            e.Level == LogLevel.Warning && e.Message.Contains("administrator", StringComparison.Ordinal));
    }

    private sealed class CapturingLogger<T> : ILogger<T>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = new();

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, formatter(state, exception)));
    }

    private sealed class TestDbContextFactory(DbContextOptions<AppDbContext> options) : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new AppDbContext(options));
    }
}
