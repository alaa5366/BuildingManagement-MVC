using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace BuildingManagement.Tests;

public class BuildingCommandServiceTests
{
    private sealed class TestContextFactory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);
        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new AppDbContext(options));
    }

    private static DbContextOptions<AppDbContext> CreateOptions() =>
        new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase("building-command-" + Guid.NewGuid().ToString("N"))
            // The mapper wraps its save in a transaction; the in-memory provider
            // has no transactions, so ignore that warning in tests.
            .ConfigureWarnings(w => w.Ignore(
                Microsoft.EntityFrameworkCore.Diagnostics.InMemoryEventId.TransactionIgnoredWarning))
            .Options;

    private static BuildingCommandService CreateService(DbContextOptions<AppDbContext> options)
    {
        var factory = new TestContextFactory(options);
        var store = new BuildingSqlStore(factory, NullLogger<BuildingSqlStore>.Instance);
        return new BuildingCommandService(new BuildingsService(store, NullLogger<BuildingsService>.Instance));
    }

    private static BuildingCreateCommand CreateCommand(
        string name = "Tower", string pin = "123456", string whatsapp = "01000000001",
        string? buildingNumber = null) =>
        new(name, buildingNumber, pin, whatsapp, null, false, false);

    [Fact]
    public async Task CreateAsync_InvalidName_ReturnsValidationFailed()
    {
        var result = await CreateService(CreateOptions()).CreateAsync(CreateCommand(name: "x"));

        Assert.Equal(BuildingCommandOutcome.ValidationFailed, result.Outcome);
        Assert.False(string.IsNullOrWhiteSpace(result.Error));
    }

    [Fact]
    public async Task CreateAsync_InvalidPin_ReturnsValidationFailed()
    {
        var result = await CreateService(CreateOptions()).CreateAsync(CreateCommand(pin: "123"));

        Assert.Equal(BuildingCommandOutcome.ValidationFailed, result.Outcome);
    }

    [Fact]
    public async Task CreateAsync_InvalidWhatsApp_ReturnsValidationFailed()
    {
        var result = await CreateService(CreateOptions()).CreateAsync(CreateCommand(whatsapp: "abc"));

        Assert.Equal(BuildingCommandOutcome.ValidationFailed, result.Outcome);
    }

    [Fact]
    public async Task CreateAsync_InvalidBuildingNumber_ReturnsValidationFailed()
    {
        var result = await CreateService(CreateOptions()).CreateAsync(CreateCommand(buildingNumber: "TOWER-1"));

        Assert.Equal(BuildingCommandOutcome.ValidationFailed, result.Outcome);
    }

    [Fact]
    public async Task CreateAsync_ValidCommand_CreatesBuilding()
    {
        var options = CreateOptions();

        var result = await CreateService(options).CreateAsync(CreateCommand());

        Assert.Equal(BuildingCommandOutcome.Created, result.Outcome);
        Assert.False(string.IsNullOrEmpty(result.BuildingId));
        Assert.Equal("BLD-001", result.BuildingNumber);

        await using var db = new AppDbContext(options);
        Assert.Equal(1, await db.Buildings.CountAsync());
    }

    [Fact]
    public async Task CreateAsync_ExplicitNumber_IsKept()
    {
        var result = await CreateService(CreateOptions()).CreateAsync(CreateCommand(buildingNumber: "BLD-042"));

        Assert.Equal(BuildingCommandOutcome.Created, result.Outcome);
        Assert.Equal("BLD-042", result.BuildingNumber);
    }

    [Fact]
    public async Task UpdateAsync_ShortName_ReturnsValidationFailed()
    {
        var options = CreateOptions();
        await using (var db = new AppDbContext(options))
        {
            db.Buildings.Add(new BuildingEntity { Id = "B1", Name = "Tower", BuildingNumber = "BLD-001" });
            await db.SaveChangesAsync();
        }

        var result = await CreateService(options).UpdateAsync(
            new BuildingUpdateCommand("B1", "x", null, null, null));

        Assert.Equal(BuildingCommandOutcome.ValidationFailed, result.Outcome);
    }

    [Fact]
    public async Task UpdateAsync_UnknownBuilding_ReturnsValidationFailedWithError()
    {
        var result = await CreateService(CreateOptions()).UpdateAsync(
            new BuildingUpdateCommand("missing", "New name", null, null, null));

        Assert.Equal(BuildingCommandOutcome.ValidationFailed, result.Outcome);
        Assert.False(string.IsNullOrWhiteSpace(result.Error));
    }

    [Fact]
    public async Task UpdateAsync_ValidCommand_UpdatesBuilding()
    {
        var options = CreateOptions();
        await using (var db = new AppDbContext(options))
        {
            db.Buildings.Add(new BuildingEntity
            {
                Id = "B1",
                Name = "Tower",
                BuildingNumber = "BLD-001",
                RowVersion = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }
            });
            await db.SaveChangesAsync();
        }

        var result = await CreateService(options).UpdateAsync(
            new BuildingUpdateCommand("B1", "Renamed", "BLD-001", "01000000002", null));

        Assert.Equal(BuildingCommandOutcome.Updated, result.Outcome);
        await using var verify = new AppDbContext(options);
        Assert.Equal("Renamed", (await verify.Buildings.SingleAsync(x => x.Id == "B1")).Name);
    }
}
