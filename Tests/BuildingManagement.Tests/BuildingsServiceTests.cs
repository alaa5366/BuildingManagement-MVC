using BuildingManagementMvc.Data;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace BuildingManagement.Tests;

public class BuildingsServiceTests
{
    // كلاس Fake بيورث من BuildingSqlStore عشان نتحكم في البيانات اللي بترجع
    private class FakeBuildingStore : BuildingSqlStore
    {
        public List<Building> SummariesToReturn = new();
        public List<Building> SummariesWithCountsToReturn = new();
        public string? BuildingIdToReturn = null;
        public Building? BuildingToReturn = null;
        public int SaveFullCallCount;

        public FakeBuildingStore() : base(null!, null!) { }

        public override Task<List<Building>> GetSummariesAsync(CancellationToken ct = default) => Task.FromResult(SummariesToReturn);
        public override Task<List<Building>> GetSummariesWithCountsAsync(CancellationToken ct = default) => Task.FromResult(SummariesWithCountsToReturn);
        public override Task<string?> FindBuildingIdByApartmentAsync(string apartmentId, CancellationToken ct = default) => Task.FromResult(BuildingIdToReturn);
        public override Task<Building?> GetByIdAsync(string id, CancellationToken ct = default) => Task.FromResult(BuildingToReturn);
        public override Task SaveFullAsync(Building building, CancellationToken ct = default)
        {
            SaveFullCallCount++;
            return Task.CompletedTask;
        }
    }

    private readonly FakeBuildingStore _fakeStore;
    private readonly BuildingsService _service;

    public BuildingsServiceTests()
    {
        _fakeStore = new FakeBuildingStore();
        var mockLogger = NullLogger<BuildingsService>.Instance;
        _service = new BuildingsService(_fakeStore, mockLogger);
    }

    // ================================================================
    // GetSummariesAsync
    // ================================================================

    [Fact]
    public async Task GetSummariesAsync_ReturnsListOfSummaries()
    {
        _fakeStore.SummariesToReturn = new List<Building>
        {
            new() { Id = "b1", Name = "Tower 1", BuildingNumber = "BLD-001" },
            new() { Id = "b2", Name = "Tower 2", BuildingNumber = "BLD-002" }
        };

        var result = await _service.GetSummariesAsync();

        Assert.NotNull(result);
        Assert.Equal(2, result.Count);
        Assert.Equal("Tower 1", result[0].Name);
    }

    [Fact]
    public async Task GetSummariesAsync_WhenStoreReturnsEmpty_ReturnsEmptyList()
    {
        _fakeStore.SummariesToReturn = new List<Building>();

        var result = await _service.GetSummariesAsync();

        Assert.NotNull(result);
        Assert.Empty(result);
    }

    // ================================================================
    // GetSummariesWithCountsAsync
    // ================================================================

    [Fact]
    public async Task GetSummariesWithCountsAsync_ReturnsBuildingsWithCounts()
    {
        _fakeStore.SummariesWithCountsToReturn = new List<Building>
        {
            new()
            {
                Id = "b1",
                Name = "Tower 1",
                Apartments = new List<Apartment> { new(), new(), new() },
                Floors = new List<Floor> { new(), new() }
            }
        };

        var result = await _service.GetSummariesWithCountsAsync();

        Assert.Single(result);
        Assert.Equal(3, result[0].Apartments.Count);
        Assert.Equal(2, result[0].Floors.Count);
    }

    // ================================================================
    // FindBuildingIdByApartmentAsync
    // ================================================================

    [Theory]
    [InlineData("apt-123", "bld-456")]
    [InlineData("apt-999", "bld-888")]
    public async Task FindBuildingIdByApartmentAsync_ReturnsId_WhenFound(string aptId, string expectedBldId)
    {
        _fakeStore.BuildingIdToReturn = expectedBldId;

        var result = await _service.FindBuildingIdByApartmentAsync(aptId);

        Assert.Equal(expectedBldId, result);
    }

    [Fact]
    public async Task FindBuildingIdByApartmentAsync_ReturnsNull_WhenNotFound()
    {
        _fakeStore.BuildingIdToReturn = null;

        var result = await _service.FindBuildingIdByApartmentAsync("ghost");

        Assert.Null(result);
    }

    // ================================================================
    // GetByIdAsync
    // ================================================================

    [Fact]
    public async Task GetByIdAsync_ReturnsBuilding_WhenExists()
    {
        _fakeStore.BuildingToReturn = new Building { Id = "b1", Name = "Tower" };

        var result = await _service.GetByIdAsync("b1");

        Assert.NotNull(result);
        Assert.Equal("b1", result.Id);
    }

    // ================================================================
    // AddFloorAsync
    // ================================================================

    [Fact]
    public async Task AddFloorAsync_CreatesApartmentsWithOwnerAndPin()
    {
        _fakeStore.BuildingToReturn = new Building
        {
            Id = "b1",
            Name = "Tower",
            Floors = new List<Floor>(),
            Apartments = new List<Apartment>()
        };

        var (floorId, created) = await _service.AddFloorAsync("b1", "Ground", new()
        {
            ("Ali", "+201119221000", "123456"),
            ("Sara", "+201119221001", "567890")
        });

        Assert.False(string.IsNullOrWhiteSpace(floorId));
        Assert.Equal(2, created.Count);
        Assert.Equal("Ali", created[0].Owner);
        Assert.Equal("+201119221000", created[0].Phone);
        Assert.Equal("123456", created[0].Pin);
        Assert.Equal("Sara", created[1].Owner);
        Assert.Equal("567890", created[1].Pin);
        Assert.Single(_fakeStore.BuildingToReturn.Floors);
        Assert.Equal(2, _fakeStore.BuildingToReturn.Apartments.Count);
        Assert.All(_fakeStore.BuildingToReturn.Apartments, a => Assert.Equal(floorId, a.FloorId));
        Assert.Equal(new[] { "Ali", "Sara" },
            _fakeStore.BuildingToReturn.Apartments.Select(a => a.Owner).ToArray());
        Assert.Equal(1, _fakeStore.SaveFullCallCount);
    }

    // ================================================================
    // Soft delete / restore
    // ================================================================

    private Building SeedBuildingWithApartments() => new()
    {
        Id = "b1",
        Name = "Tower",
        Floors = new List<Floor>
        {
            new() { Id = "f1", Label = "Ground", Order = 0 },
            new() { Id = "f2", Label = "First", Order = 1 }
        },
        Apartments = new List<Apartment>
        {
            new() { Id = "a1", FloorId = "f1", Number = 1, Owner = "Ali", Closed = false },
            new() { Id = "a2", FloorId = "f1", Number = 2, Owner = "Sara", Closed = false },
            new() { Id = "a3", FloorId = "f2", Number = 3, Owner = "Omar", Closed = true }
        }
    };

    [Fact]
    public async Task DeleteApartmentAsync_SoftDeletesAndClosesApartment()
    {
        var building = SeedBuildingWithApartments();
        _fakeStore.BuildingToReturn = building;

        await _service.DeleteApartmentAsync("b1", "a1", "admin-1");

        var apt = building.Apartments.Single(a => a.Id == "a1");
        Assert.True(apt.Deleted);
        Assert.True(apt.Closed);
        Assert.NotNull(apt.DeletedAtUtc);
        Assert.Equal("admin-1", apt.DeletedBy);
        Assert.Equal(1, _fakeStore.SaveFullCallCount);
        // Other apartments unaffected
        Assert.False(building.Apartments.Single(a => a.Id == "a2").Deleted);
    }

    [Fact]
    public async Task RestoreApartmentAsync_RestoresAndReopensApartment()
    {
        var building = SeedBuildingWithApartments();
        _fakeStore.BuildingToReturn = building;

        await _service.DeleteApartmentAsync("b1", "a1", "admin-1");
        await _service.RestoreApartmentAsync("b1", "a1");

        var apt = building.Apartments.Single(a => a.Id == "a1");
        Assert.False(apt.Deleted);
        Assert.False(apt.Closed);
        Assert.Null(apt.DeletedAtUtc);
        Assert.Equal("", apt.DeletedBy);
        Assert.NotNull(apt.OpenDate);
    }

    [Fact]
    public async Task DeleteFloorAsync_SoftDeletesFloorAndAllItsApartments()
    {
        var building = SeedBuildingWithApartments();
        _fakeStore.BuildingToReturn = building;

        await _service.DeleteFloorAsync("b1", "f1", "admin-1");

        var floor = building.Floors.Single(f => f.Id == "f1");
        Assert.True(floor.Deleted);
        Assert.NotNull(floor.DeletedAtUtc);
        Assert.Equal("admin-1", floor.DeletedBy);
        Assert.True(building.Apartments.Single(a => a.Id == "a1").Deleted);
        Assert.True(building.Apartments.Single(a => a.Id == "a2").Deleted);
        // Other floor untouched
        Assert.False(building.Floors.Single(f => f.Id == "f2").Deleted);
        Assert.False(building.Apartments.Single(a => a.Id == "a3").Deleted);
    }

    [Fact]
    public async Task RestoreFloorAsync_RestoresFloorAndAllItsApartments()
    {
        var building = SeedBuildingWithApartments();
        _fakeStore.BuildingToReturn = building;

        await _service.DeleteFloorAsync("b1", "f1", "admin-1");
        await _service.RestoreFloorAsync("b1", "f1");

        var floor = building.Floors.Single(f => f.Id == "f1");
        Assert.False(floor.Deleted);
        Assert.Null(floor.DeletedAtUtc);
        Assert.Equal("", floor.DeletedBy);
        Assert.False(building.Apartments.Single(a => a.Id == "a1").Deleted);
        Assert.False(building.Apartments.Single(a => a.Id == "a2").Deleted);
    }

    [Fact]
    public async Task DeleteApartmentAsync_WhenAlreadyDeleted_DoesNotSaveAgain()
    {
        var building = SeedBuildingWithApartments();
        building.Apartments.Single(a => a.Id == "a1").Deleted = true;
        _fakeStore.BuildingToReturn = building;

        await _service.DeleteApartmentAsync("b1", "a1", "admin-1");

        Assert.Equal(0, _fakeStore.SaveFullCallCount);
    }
}