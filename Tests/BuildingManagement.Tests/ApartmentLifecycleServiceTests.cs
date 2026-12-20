using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace BuildingManagement.Tests;

public class ApartmentLifecycleServiceTests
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
    private readonly Mock<IAuditLogger> _audit = new();

    private ApartmentLifecycleService CreateService(DbContextOptions<AppDbContext> options)
    {
        var buildings = new BuildingsService(_store, NullLogger<BuildingsService>.Instance);
        var notifications = new TargetNotificationsService(new TestContextFactory(options));
        return new ApartmentLifecycleService(
            buildings,
            new WalletService(),
            notifications,
            _audit.Object,
            NullLogger<ApartmentLifecycleService>.Instance);
    }

    private static DbContextOptions<AppDbContext> CreateOptions() =>
        new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase("apt-lifecycle-" + Guid.NewGuid().ToString("N"))
            .Options;

    private static Building BuildingWithApartment(bool closed = false, bool disabled = false) => new()
    {
        Id = "B1",
        Name = "Tower",
        BuildingNumber = "BLD-1",
        Apartments =
        {
            new Apartment { Id = "A1", Number = 7, FloorId = "F1", Closed = closed, Disabled = disabled }
        }
    };

    private static async Task SeedNotificationTargetAsync(DbContextOptions<AppDbContext> options)
    {
        await using var db = new AppDbContext(options);
        db.Buildings.Add(new BuildingEntity { Id = "B1", BuildingNumber = "BLD-1", Name = "Tower" });
        db.Apartments.Add(new ApartmentEntity { BuildingId = "B1", Id = "A1", FloorId = "F1", Number = 7 });
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task OpenAsync_UnknownBuilding_ReturnsNotFound()
    {
        var options = CreateOptions();
        _store.BuildingToReturn = null;

        var result = await CreateService(options).OpenAsync("B1", "A1", "admin-1");

        Assert.Equal(ApartmentLifecycleOutcome.NotFound, result.Outcome);
        Assert.Equal(0, _store.SaveFullCallCount);
    }

    [Fact]
    public async Task OpenAsync_UnknownApartment_ReturnsNotFound()
    {
        var options = CreateOptions();
        _store.BuildingToReturn = BuildingWithApartment();

        var result = await CreateService(options).OpenAsync("B1", "missing", "admin-1");

        Assert.Equal(ApartmentLifecycleOutcome.NotFound, result.Outcome);
        Assert.Equal(0, _store.SaveFullCallCount);
    }

    [Fact]
    public async Task OpenAsync_AlreadyOpen_DoesNotSaveOrAudit()
    {
        var options = CreateOptions();
        _store.BuildingToReturn = BuildingWithApartment(closed: false);

        var result = await CreateService(options).OpenAsync("B1", "A1", "admin-1");

        Assert.Equal(ApartmentLifecycleOutcome.AlreadyOpen, result.Outcome);
        Assert.Equal(7, result.ApartmentNumber);
        Assert.Equal(0, _store.SaveFullCallCount);
        _audit.Verify(a => a.LogAsync(
            It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(),
            It.IsAny<string?>(), It.IsAny<object?>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task OpenAsync_ClosedApartment_OpensSavesNotifiesAndAudits()
    {
        var options = CreateOptions();
        await SeedNotificationTargetAsync(options);
        var building = BuildingWithApartment(closed: true);
        building.Apartments[0].CloseDate = "2026-01-01T00:00:00Z";
        _store.BuildingToReturn = building;

        var result = await CreateService(options).OpenAsync("B1", "A1", "admin-1");

        Assert.Equal(ApartmentLifecycleOutcome.Opened, result.Outcome);
        Assert.False(building.Apartments[0].Closed);
        Assert.Null(building.Apartments[0].CloseDate);
        Assert.False(string.IsNullOrEmpty(building.Apartments[0].OpenDate));
        Assert.Equal(1, _store.SaveFullCallCount);
        _audit.Verify(a => a.LogAsync(
            "apartment.opened", "B1", "A1", "admin-1", "admin",
            It.IsAny<object?>(), "warning"), Times.Once);
    }

    [Fact]
    public async Task CloseAsync_OpenApartment_ClosesAppendsReasonAndAudits()
    {
        var options = CreateOptions();
        await SeedNotificationTargetAsync(options);
        var building = BuildingWithApartment(closed: false);
        building.Apartments[0].Notes = "existing";
        _store.BuildingToReturn = building;

        var result = await CreateService(options).CloseAsync("B1", "A1", "moved out", "admin-1");

        Assert.Equal(ApartmentLifecycleOutcome.Closed, result.Outcome);
        Assert.True(building.Apartments[0].Closed);
        Assert.False(string.IsNullOrEmpty(building.Apartments[0].CloseDate));
        Assert.Contains("moved out", building.Apartments[0].Notes);
        Assert.Equal(1, _store.SaveFullCallCount);
        _audit.Verify(a => a.LogAsync(
            "apartment.closed", "B1", "A1", "admin-1", "admin",
            It.IsAny<object?>(), "warning"), Times.Once);
    }

    [Fact]
    public async Task CloseAsync_AlreadyClosed_ReturnsAlreadyClosed()
    {
        var options = CreateOptions();
        _store.BuildingToReturn = BuildingWithApartment(closed: true);

        var result = await CreateService(options).CloseAsync("B1", "A1", null, "admin-1");

        Assert.Equal(ApartmentLifecycleOutcome.AlreadyClosed, result.Outcome);
        Assert.Equal(0, _store.SaveFullCallCount);
    }

    [Fact]
    public async Task DisableAsync_DisablesApartmentAndEnableAsyncReversesIt()
    {
        var options = CreateOptions();
        await SeedNotificationTargetAsync(options);
        var building = BuildingWithApartment(disabled: false);
        _store.BuildingToReturn = building;
        var service = CreateService(options);

        var disabled = await service.DisableAsync("B1", "A1", "unpaid", "admin-1");
        Assert.Equal(ApartmentLifecycleOutcome.Disabled, disabled.Outcome);
        Assert.True(building.Apartments[0].Disabled);
        Assert.Equal("unpaid", building.Apartments[0].DisabledReason);

        var disabledAgain = await service.DisableAsync("B1", "A1", null, "admin-1");
        Assert.Equal(ApartmentLifecycleOutcome.AlreadyDisabled, disabledAgain.Outcome);

        var enabled = await service.EnableAsync("B1", "A1", "paid", "admin-1");
        Assert.Equal(ApartmentLifecycleOutcome.Enabled, enabled.Outcome);
        Assert.False(building.Apartments[0].Disabled);
        Assert.Equal("", building.Apartments[0].DisabledReason);

        var enabledAgain = await service.EnableAsync("B1", "A1", null, "admin-1");
        Assert.Equal(ApartmentLifecycleOutcome.AlreadyEnabled, enabledAgain.Outcome);
    }

    [Fact]
    public async Task NotificationFailure_DoesNotBreakTheOperation()
    {
        var options = CreateOptions();
        // No building/apartment seeded: the notification write throws, and the
        // service must swallow it (only logging) while completing the lifecycle change.
        _store.BuildingToReturn = BuildingWithApartment(disabled: true);
        var service = CreateService(options);

        var result = await service.EnableAsync("B1", "A1", null, "admin-1");

        Assert.Equal(ApartmentLifecycleOutcome.Enabled, result.Outcome);
        Assert.Equal(1, _store.SaveFullCallCount);
    }
}
