using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace BuildingManagement.Tests;

public sealed class WalletReceiptAccessServiceTests
{
    [Fact]
    public async Task Receipt_metadata_is_scoped_to_the_deposit_building_and_resident_apartment()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        var periodId = Guid.NewGuid();
        var residentDepositId = Guid.NewGuid();
        var neighborDepositId = Guid.NewGuid();
        var otherBuildingDepositId = Guid.NewGuid();

        await using (var db = new AppDbContext(options))
        {
            db.FinancialPeriods.AddRange(
                new FinancialPeriodEntity
                {
                    PeriodId = periodId, BuildingId = "B1", PeriodKey = "2026-11",
                    TimeZoneId = "Africa/Cairo", Status = FinancialPeriodStatus.Open,
                    StartsAtUtc = DateTime.UtcNow.AddDays(-1), EndsAtUtc = DateTime.UtcNow.AddDays(30),
                    CreatedAtUtc = DateTime.UtcNow
                },
                new FinancialPeriodEntity
                {
                    PeriodId = Guid.NewGuid(), BuildingId = "B2", PeriodKey = "2026-11",
                    TimeZoneId = "Africa/Cairo", Status = FinancialPeriodStatus.Open,
                    StartsAtUtc = DateTime.UtcNow.AddDays(-1), EndsAtUtc = DateTime.UtcNow.AddDays(30),
                    CreatedAtUtc = DateTime.UtcNow
                });
            var otherPeriodId = db.FinancialPeriods.Local.Single(x => x.BuildingId == "B2").PeriodId;
            db.PaymentDeposits.AddRange(
                Deposit(residentDepositId, periodId, "B1", "A1"),
                Deposit(neighborDepositId, periodId, "B1", "A2"),
                Deposit(otherBuildingDepositId, otherPeriodId, "B2", "A1"));
            await db.SaveChangesAsync();
        }

        var cloudinary = new CloudinaryService(new ConfigurationBuilder().Build(),
            NullLogger<CloudinaryService>.Instance);
        var service = new WalletReceiptAccessService(new TestContextFactory(options), cloudinary);

        Assert.NotNull(await service.GetReceiptMetadataForAdminAsync("B1", residentDepositId));
        Assert.NotNull(await service.GetReceiptMetadataForAdminAsync("B1", neighborDepositId));
        Assert.Null(await service.GetReceiptMetadataForAdminAsync("B1", otherBuildingDepositId));

        Assert.NotNull(await service.GetReceiptMetadataForResidentAsync("B1", "A1", residentDepositId));
        Assert.Null(await service.GetReceiptMetadataForResidentAsync("B1", "A1", neighborDepositId));
        Assert.Null(await service.GetReceiptMetadataForResidentAsync("B1", "A1", otherBuildingDepositId));
    }

    [Fact]
    public async Task Receipt_metadata_rejects_an_asset_path_outside_the_building_receipt_folder()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        var periodId = Guid.NewGuid();
        var depositId = Guid.NewGuid();
        await using (var db = new AppDbContext(options))
        {
            db.FinancialPeriods.Add(new FinancialPeriodEntity
            {
                PeriodId = periodId, BuildingId = "B1", PeriodKey = "2026-11",
                TimeZoneId = "Africa/Cairo", Status = FinancialPeriodStatus.Open,
                StartsAtUtc = DateTime.UtcNow.AddDays(-1), EndsAtUtc = DateTime.UtcNow.AddDays(30),
                CreatedAtUtc = DateTime.UtcNow
            });
            db.PaymentDeposits.Add(Deposit(depositId, periodId, "B1", "A1",
                "buildings/B2/receipts/foreign-asset"));
            await db.SaveChangesAsync();
        }

        var cloudinary = new CloudinaryService(new ConfigurationBuilder().Build(),
            NullLogger<CloudinaryService>.Instance);
        var service = new WalletReceiptAccessService(new TestContextFactory(options), cloudinary);

        Assert.Null(await service.GetReceiptMetadataForAdminAsync("B1", depositId));
    }

    private static PaymentDepositEntity Deposit(
        Guid id, Guid periodId, string buildingId, string apartmentId,
        string? path = null) => new()
    {
        PaymentDepositId = id,
        PeriodId = periodId,
        BuildingId = buildingId,
        ApartmentId = apartmentId,
        Amount = 100m,
        CurrencyCode = "EGP",
        Status = PaymentDepositStatus.Pending,
        SubmittedAtUtc = DateTime.UtcNow,
        ReceiptMetadataJson = System.Text.Json.JsonSerializer.Serialize(new
        {
            Url = "https://res.cloudinary.com/demo/image/upload/legacy.png",
            Path = path ?? $"buildings/{buildingId}/receipts/receipt-{id:N}",
            DeliveryType = "authenticated",
            Success = true
        }),
        SourceSystem = "application"
    };

    private sealed class TestContextFactory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);
        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new AppDbContext(options));
    }
}
