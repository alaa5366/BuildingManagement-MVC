using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// S17 coverage for <see cref="BuildingSqlStore.SaveSettingsAsync"/>: inserting a row with
/// defaults, updating an existing row and falling back when values are missing or invalid.
/// </summary>
public sealed class BuildingSqlStoreSettingsCoverageS17Tests
{
    private static IDbContextFactory<AppDbContext> CreateFactory()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase("s17-settings-" + Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        return new TestDbContextFactory(options);
    }

    private static BuildingSqlStore CreateStore(IDbContextFactory<AppDbContext> factory) =>
        new(factory, NullLogger<BuildingSqlStore>.Instance);

    [Fact]
    public async Task SaveSettingsAsync_CreatesRowWithDefaults()
    {
        var factory = CreateFactory();
        var store = CreateStore(factory);

        await store.SaveSettingsAsync("b1", new Dictionary<string, object>());

        await using var db = await factory.CreateDbContextAsync();
        var settings = await db.BuildingSettings.SingleAsync();
        Assert.Equal("b1", settings.BuildingId);
        Assert.Equal("", settings.DisplayName);
        Assert.Equal("", settings.Address);
        Assert.Equal("", settings.WhatsappNumber);
        Assert.Equal(1, settings.InvoiceDayOfMonth);
        Assert.Equal("equal", settings.ExpenseDistribution);
        Assert.Equal(50, settings.VotingQuorumPercent);
        Assert.Equal("EGP", settings.Currency);
        Assert.Null(settings.UpdatedAt);
        Assert.Equal("", settings.UpdatedBy);
    }

    [Fact]
    public async Task SaveSettingsAsync_UpdatesExistingRowFromProvidedValues()
    {
        var factory = CreateFactory();
        var store = CreateStore(factory);
        await using (var db = await factory.CreateDbContextAsync())
        {
            db.BuildingSettings.Add(new BuildingSettingsEntity { BuildingId = "b1", DisplayName = "Old" });
            await db.SaveChangesAsync();
        }

        await store.SaveSettingsAsync("b1", new Dictionary<string, object>
        {
            ["displayName"] = "Tower",
            ["address"] = "Street 1",
            ["whatsappNumber"] = "+20100",
            ["invoiceDayOfMonth"] = "7",
            ["expenseDistribution"] = "area",
            ["votingQuorumPercent"] = 33,
            ["currency"] = "USD",
            ["updatedAt"] = "2026-11-05T10:20:30.987Z",
            ["updatedBy"] = "admin"
        });

        await using var verify = await factory.CreateDbContextAsync();
        var settings = await verify.BuildingSettings.SingleAsync();
        Assert.Equal("Tower", settings.DisplayName);
        Assert.Equal("Street 1", settings.Address);
        Assert.Equal("+20100", settings.WhatsappNumber);
        Assert.Equal(7, settings.InvoiceDayOfMonth);
        Assert.Equal("area", settings.ExpenseDistribution);
        Assert.Equal(33, settings.VotingQuorumPercent);
        Assert.Equal("USD", settings.Currency);
        Assert.Equal(new DateTime(2026, 11, 5, 10, 20, 30, DateTimeKind.Utc), settings.UpdatedAt);
        Assert.Equal("admin", settings.UpdatedBy);
    }

    [Fact]
    public async Task SaveSettingsAsync_FallsBackToDefaultsForInvalidValues()
    {
        var factory = CreateFactory();
        var store = CreateStore(factory);

        await store.SaveSettingsAsync("b1", new Dictionary<string, object>
        {
            ["displayName"] = null!,
            ["invoiceDayOfMonth"] = "not-a-number",
            ["votingQuorumPercent"] = "not-a-number",
            ["updatedAt"] = "not-a-date",
            ["updatedBy"] = null!
        });

        await using var db = await factory.CreateDbContextAsync();
        var settings = await db.BuildingSettings.SingleAsync();
        Assert.Equal("", settings.DisplayName);
        Assert.Equal(1, settings.InvoiceDayOfMonth);
        Assert.Equal(50, settings.VotingQuorumPercent);
        Assert.Null(settings.UpdatedAt);
        Assert.Equal("", settings.UpdatedBy);
    }

    private sealed class TestDbContextFactory(DbContextOptions<AppDbContext> options) : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new AppDbContext(options));
    }
}
