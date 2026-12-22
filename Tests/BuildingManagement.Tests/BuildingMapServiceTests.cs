using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace BuildingManagement.Tests;

public sealed class BuildingMapServiceTests
{
    private const string BuildingId = "b1";
    private const string Month = "2026-12";
    private readonly DbContextOptions<AppDbContext> _options;
    private readonly BuildingMapService _service;

    public BuildingMapServiceTests()
    {
        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        var factory = new TestDbContextFactory(_options);
        _service = new BuildingMapService(
            new TargetWalletReadService(factory),
            new PresenceService(factory, NullLogger<PresenceService>.Instance));
    }

    [Fact]
    public async Task BuildAsync_MapsFloorsApartmentsWalletAndPresence()
    {
        await SeedWalletAsync();
        var building = CreateBuilding();

        var vm = await _service.BuildAsync(building, Month);

        Assert.Same(building, vm.Building);
        Assert.Equal(Month, vm.CurrentMonth);
        Assert.Equal(2, vm.Floors.Count);
        Assert.Equal(new[] { "f1", "f3" }, vm.Floors.Select(floor => floor.FloorId));
        Assert.Equal(new[] { "apt1", "apt2" }, vm.Floors[0].Apartments.Select(card => card.Apt.Id));
        Assert.Equal(new[] { "apt3", "apt4", "apt5", "apt6" }, vm.Floors[1].Apartments.Select(card => card.Apt.Id));

        var stats = vm.Stats;
        Assert.Equal(2, stats.FloorsCount);
        Assert.Equal(7, stats.AptsCount);
        Assert.Equal(6, stats.OpenAptsCount);
        Assert.Equal(1, stats.ClosedAptsCount);
        Assert.Equal(-50m, stats.TotalBalance);
        Assert.Equal(1, stats.DebtorsCount);
        Assert.Equal(0, stats.CreditorsCount);
        Assert.Equal(1, stats.OnlineCount);
        Assert.Equal(1, stats.PendingDepositsCount);

        Assert.Equal("disabled", vm.Floors[0].Apartments.Single(card => card.Apt.Id == "apt1").Status);
        Assert.Equal("closed", vm.Floors[0].Apartments.Single(card => card.Apt.Id == "apt2").Status);
        Assert.Equal("online", vm.Floors[1].Apartments.Single(card => card.Apt.Id == "apt3").Status);
        Assert.Equal("negative", vm.Floors[1].Apartments.Single(card => card.Apt.Id == "apt4").Status);
        Assert.Equal("recent", vm.Floors[1].Apartments.Single(card => card.Apt.Id == "apt5").Status);
        Assert.Equal("offline", vm.Floors[1].Apartments.Single(card => card.Apt.Id == "apt6").Status);
        Assert.DoesNotContain(vm.Floors.SelectMany(floor => floor.Apartments), card => card.Apt.Id == "apt9");
    }

    [Fact]
    public async Task BuildAsync_CanSkipWalletAndPresence()
    {
        var vm = await _service.BuildAsync(CreateBuilding(), Month, includeWallet: false, includePresence: false);

        Assert.Equal(0m, vm.Stats.TotalBalance);
        Assert.Equal(0, vm.Stats.OnlineCount);
        Assert.Equal("offline", vm.Floors[1].Apartments.Single(card => card.Apt.Id == "apt3").Status);
    }

    [Fact]
    public async Task GetApartmentDetailsAsync_ReturnsNullForUnknownApartment()
    {
        Assert.Null(await _service.GetApartmentDetailsAsync(CreateBuilding(), "missing", Month));
    }

    [Fact]
    public async Task GetApartmentDetailsAsync_MapsApartmentWalletAndPresence()
    {
        await SeedWalletAsync();
        var building = CreateBuilding();

        var negative = await _service.GetApartmentDetailsAsync(building, "apt4", Month);
        var online = await _service.GetApartmentDetailsAsync(building, "apt3", Month);
        var recent = await _service.GetApartmentDetailsAsync(building, "apt5", Month);
        var disabled = await _service.GetApartmentDetailsAsync(building, "apt1", Month);
        var closed = await _service.GetApartmentDetailsAsync(building, "apt2", Month);
        var offline = await _service.GetApartmentDetailsAsync(building, "apt6", Month);

        Assert.NotNull(negative);
        Assert.Equal(-50m, negative!.Balance);
        Assert.Equal("Tower", negative.BuildingName);
        Assert.Equal("7", negative.BuildingNumber);
        Assert.Equal(Month, negative.CurrentMonth);
        Assert.Equal("Floor 3", negative.FloorLabel);
        Assert.Equal("🔴", negative.StatusIcon);
        Assert.Equal(1, negative.PendingDepositsCount);

        Assert.Equal("🟢", online!.StatusIcon);
        Assert.Equal("🟡", recent!.StatusIcon);
        Assert.Equal("🚫", disabled!.StatusIcon);
        Assert.Equal("🔵", closed!.StatusIcon);
        Assert.Equal("⚪", offline!.StatusIcon);
        Assert.False(string.IsNullOrEmpty(offline.LastSeenText));
    }

    [Fact]
    public async Task GetApartmentDetailsAsync_CanSkipWalletAndPresence()
    {
        var details = await _service.GetApartmentDetailsAsync(
            CreateBuilding(), "apt4", Month, includeWallet: false, includePresence: false);

        Assert.NotNull(details);
        Assert.Equal(0m, details!.Balance);
        Assert.False(details.IsOnline);
        Assert.Equal("⚪", details.StatusIcon);
        Assert.Equal("A-4", details.AptLabel);
        Assert.Equal("Floor 3", details.FloorLabel);
    }

    private Building CreateBuilding() => new()
    {
        Id = BuildingId,
        Name = "Tower",
        BuildingNumber = "7",
        Floors =
        [
            new Floor { Id = "f1", Label = "Floor 1", Order = 0 },
            new Floor { Id = "f2", Label = "Deleted", Order = 1, Deleted = true },
            new Floor { Id = "f3", Label = "Floor 3", Order = 1 }
        ],
        Apartments =
        [
            new Apartment { Id = "apt1", FloorId = "f1", Number = 1, Disabled = true, DisabledReason = "maintenance" },
            new Apartment { Id = "apt2", FloorId = "f1", Number = 2, Closed = true },
            new Apartment { Id = "apt3", FloorId = "f3", Number = 3 },
            new Apartment { Id = "apt4", FloorId = "f3", Number = 4, Label = "A-4" },
            new Apartment { Id = "apt5", FloorId = "f3", Number = 5 },
            new Apartment { Id = "apt6", FloorId = "f3", Number = 6 },
            new Apartment { Id = "apt9", FloorId = "f2", Number = 9 },
            new Apartment { Id = "apt10", FloorId = "f1", Number = 10, Deleted = true }
        ]
    };

    private async Task SeedWalletAsync()
    {
        var periodId = Guid.NewGuid();
        var transactionId = Guid.NewGuid();
        await using var db = new AppDbContext(_options);
        db.BuildingSettings.Add(new BuildingSettingsEntity { BuildingId = BuildingId, Currency = "EGP" });
        db.FinancialPeriods.Add(new FinancialPeriodEntity
        {
            PeriodId = periodId, BuildingId = BuildingId, PeriodKey = Month,
            TimeZoneId = "Africa/Cairo", Status = FinancialPeriodStatus.Open,
            StartsAtUtc = DateTime.UtcNow.AddMonths(-1), EndsAtUtc = DateTime.UtcNow.AddMonths(1),
            CreatedAtUtc = DateTime.UtcNow.AddMonths(-1)
        });
        db.LedgerTransactions.Add(new LedgerTransactionEntity
        {
            LedgerTransactionId = transactionId, BuildingId = BuildingId, PeriodId = periodId,
            Kind = LedgerTransactionKind.MonthlyCharge, Status = LedgerTransactionStatus.Posted,
            IdempotencyKey = "charge-1", CreatedAtUtc = DateTime.UtcNow
        });
        db.LedgerEntries.Add(new LedgerEntryEntity
        {
            LedgerEntryId = Guid.NewGuid(), LedgerTransactionId = transactionId, PeriodId = periodId,
            BuildingId = BuildingId, ApartmentId = "apt4", EntryKind = LedgerEntryKind.MonthlyCharge,
            SignedAmount = -50m, CurrencyCode = "EGP", EffectiveAtUtc = DateTime.UtcNow,
            CreatedAtUtc = DateTime.UtcNow
        });
        db.PaymentDeposits.Add(new PaymentDepositEntity
        {
            PaymentDepositId = Guid.NewGuid(), PeriodId = periodId, BuildingId = BuildingId,
            ApartmentId = "apt4", Amount = 100m, CurrencyCode = "EGP",
            Status = PaymentDepositStatus.Pending, SubmittedAtUtc = DateTime.UtcNow
        });
        db.PresenceSessions.Add(new PresenceSessionEntity
        {
            PresenceSessionId = Guid.NewGuid(), BuildingId = BuildingId, ApartmentId = "apt3",
            Status = 0, LastSeenAtUtc = DateTime.UtcNow, ExpiresAtUtc = DateTime.UtcNow.AddMinutes(5)
        });
        db.PresenceSessions.Add(new PresenceSessionEntity
        {
            PresenceSessionId = Guid.NewGuid(), BuildingId = BuildingId, ApartmentId = "apt5",
            Status = 0, LastSeenAtUtc = DateTime.UtcNow.AddHours(-1), ExpiresAtUtc = DateTime.UtcNow.AddMinutes(5)
        });
        await db.SaveChangesAsync();
    }

    private sealed class TestDbContextFactory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(new AppDbContext(options));
    }
}
