using BuildingManagementMvc.Data;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace BuildingManagement.Tests;

public class BuildingStructureServiceTests
{
    private sealed class FakeBuildingStore : BuildingSqlStore
    {
        public Building? BuildingToReturn;
        public int SaveFullCallCount;

        public FakeBuildingStore() : base(null!, null!) { }

        public override Task<Building?> GetByIdAsync(string id, CancellationToken ct = default) =>
            Task.FromResult(BuildingToReturn);

        public override Task SaveFullAsync(Building building, CancellationToken ct = default)
        {
            SaveFullCallCount++;
            return Task.CompletedTask;
        }
    }

    private sealed class TestContextFactory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);
        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new AppDbContext(options));
    }

    private readonly FakeBuildingStore _store = new();

    private BuildingStructureService CreateService()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase("building-structure-" + Guid.NewGuid().ToString("N"))
            .Options;

        var buildings = new BuildingsService(_store, NullLogger<BuildingsService>.Instance);
        var residents = new ResidentsService(
            new TestContextFactory(options),
            new Mock<IAuditLogger>().Object,
            new BcryptPasswordHasher(),
            new TenantMembershipProvisioner(),
            NullLogger<ResidentsService>.Instance);

        return new BuildingStructureService(
            buildings, residents, NullLogger<BuildingStructureService>.Instance);
    }

    private static Building Building() => new()
    {
        Id = "B1",
        Name = "Tower",
        BuildingNumber = "BLD-1",
        Floors = { new Floor { Id = "F1", Label = "Ground", Order = 0 } },
        Apartments = { new Apartment { Id = "A1", Number = 1, FloorId = "F1", Owner = "Owner" } }
    };

    [Fact]
    public async Task AddFloor_WithMismatchedPins_ReturnsValidationFailed()
    {
        _store.BuildingToReturn = Building();

        var result = await CreateService().AddFloorAsync(
            "B1", "New floor", "Owner One", "01000000001", "12", "admin-1");

        Assert.Equal(BuildingStructureOutcome.ValidationFailed, result.Outcome);
        Assert.Equal(0, _store.SaveFullCallCount);
    }

    [Fact]
    public async Task AddApartment_WithShortPin_ReturnsValidationFailed()
    {
        _store.BuildingToReturn = Building();

        var result = await CreateService().AddApartmentAsync(
            "B1", "F1", "Owner", "01000000001", "123", "admin-1");

        Assert.Equal(BuildingStructureOutcome.ValidationFailed, result.Outcome);
        Assert.Equal(0, _store.SaveFullCallCount);
    }

    [Fact]
    public async Task AddFloor_WhenResidentLoginCannotBeCreated_ReportsFailureCount()
    {
        _store.BuildingToReturn = Building();

        var result = await CreateService().AddFloorAsync(
            "B1", "New floor", "Owner One,Owner Two", "01000000001,01000000002", "123456,123456", "admin-1");

        Assert.Equal(BuildingStructureOutcome.ResidentLoginFailed, result.Outcome);
        Assert.Equal(2, result.FailedCount);
        Assert.Equal(1, _store.SaveFullCallCount);
    }

    [Fact]
    public async Task DeleteAndRestoreApartment_ToggleTheSoftDeleteFlag()
    {
        var building = Building();
        _store.BuildingToReturn = building;
        var service = CreateService();

        await service.DeleteApartmentAsync("B1", "A1", "admin-1");
        Assert.True(building.Apartments[0].Deleted);

        await service.RestoreApartmentAsync("B1", "A1", "admin-1");
        Assert.False(building.Apartments[0].Deleted);
    }

    [Fact]
    public async Task DeleteFloor_UnknownBuilding_ReturnsNotFound()
    {
        _store.BuildingToReturn = null;

        var result = await CreateService().DeleteFloorAsync("B1", "F1", "admin-1");

        Assert.Equal(BuildingStructureOutcome.NotFound, result.Outcome);
    }

    [Fact]
    public async Task DeleteFloor_SoftDeletesTheFloor()
    {
        var building = Building();
        _store.BuildingToReturn = building;

        var result = await CreateService().DeleteFloorAsync("B1", "F1", "admin-1");

        Assert.Equal(BuildingStructureOutcome.Completed, result.Outcome);
        Assert.True(building.Floors[0].Deleted);
    }
}
