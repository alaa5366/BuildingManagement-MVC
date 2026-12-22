using System.Security.Claims;
using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BuildingManagement.Tests;

public sealed class ResidentHomeControllerTests
{
    private readonly DbContextOptions<AppDbContext> _options;

    public ResidentHomeControllerTests()
    {
        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
    }

    [Fact]
    public async Task Index_WithoutBuildingOrApartmentClaims_ReturnsEmptyView()
    {
        var controller = CreateController();

        var result = await controller.Index();

        var view = Assert.IsType<ViewResult>(result);
        Assert.Null(view.Model);
        Assert.False((bool)view.ViewData["HasData"]!);
    }

    [Fact]
    public async Task Index_ForAnExistingApartment_ReturnsViewWithAllSections()
    {
        var buildingId = Guid.NewGuid().ToString("D");
        var aptId = Guid.NewGuid().ToString("D");
        await SeedApartmentAsync(buildingId, aptId, monthlyFee: 100m);
        var controller = CreateController(Guid.NewGuid(), buildingId, aptId);

        var result = await controller.Index();

        var view = Assert.IsType<ViewResult>(result);
        var apartment = Assert.IsType<Apartment>(view.Model);
        Assert.Equal(aptId, apartment.Id);
        Assert.True((bool)view.ViewData["HasData"]!);
        Assert.NotNull(view.ViewData["Building"]);
        Assert.True((bool)view.ViewData["HasWalletFeature"]!);
        Assert.True((bool)view.ViewData["HasPollsFeature"]!);
        Assert.True((bool)view.ViewData["HasNotificationsFeature"]!);
        Assert.True((bool)view.ViewData["HasMaintenanceFeature"]!);
        Assert.True((bool)view.ViewData["HasInvoicesFeature"]!);
        Assert.True((bool)view.ViewData["HasDvrFeature"]!);
        Assert.NotNull(view.ViewData["CurrentMonth"]);
        Assert.Equal(0m, (decimal)view.ViewData["Balance"]!);
        Assert.Equal(0m, (decimal)view.ViewData["PaidThisMonth"]!);
        Assert.Equal(0m, (decimal)view.ViewData["TotalPaidAllTime"]!);
        Assert.Equal(0m, (decimal)view.ViewData["TotalExpenses"]!);
        Assert.Equal(0m, (decimal)view.ViewData["TotalRevenue"]!);
        Assert.Equal(1, (int)view.ViewData["MonthsCount"]!);
        Assert.NotNull(view.ViewData["TimelineTransactions"]);
        Assert.NotNull(view.ViewData["PendingDeposits"]);
        Assert.NotNull(view.ViewData["ActivePolls"]);
        Assert.NotNull(view.ViewData["Notifications"]);
        Assert.Equal(0, (int)view.ViewData["UnreadCount"]!);
        Assert.NotNull(view.ViewData["Maintenance"]);
        Assert.Equal(0m, (decimal)view.ViewData["LastDepositAmount"]!);
        Assert.Equal("", (string)view.ViewData["LastDepositDate"]!);
        Assert.Equal(100m, (decimal)view.ViewData["ExpectedMonthly"]!);
        Assert.Equal(0, (int)view.ViewData["ProgressPercent"]!);
        Assert.Equal(0, (int)view.ViewData["UnreadDays"]!);
    }

    [Fact]
    public async Task Index_WhenTheApartmentIsUnknown_ReturnsEmptyView()
    {
        var buildingId = Guid.NewGuid().ToString("D");
        await SeedApartmentAsync(buildingId, Guid.NewGuid().ToString("D"), monthlyFee: 100m);
        var controller = CreateController(Guid.NewGuid(), buildingId, Guid.NewGuid().ToString("D"));

        var result = await controller.Index();

        var view = Assert.IsType<ViewResult>(result);
        Assert.Null(view.Model);
        Assert.False((bool)view.ViewData["HasData"]!);
    }

    [Fact]
    public async Task Index_ComputesProgressFromConfirmedDeposits()
    {
        var buildingId = Guid.NewGuid().ToString("D");
        var aptId = Guid.NewGuid().ToString("D");
        await SeedApartmentAsync(buildingId, aptId, monthlyFee: 100m);
        var controller = CreateController(Guid.NewGuid(), buildingId, aptId);
        // First call provisions the current financial period for the building.
        await controller.Index();

        string periodKey;
        await using (var db = new AppDbContext(_options))
        {
            periodKey = (await db.FinancialPeriods.SingleAsync()).PeriodKey;
        }
        var transactionId = Guid.NewGuid();
        await using (var db = new AppDbContext(_options))
        {
            var period = await db.FinancialPeriods.SingleAsync();
            db.LedgerTransactions.Add(new LedgerTransactionEntity
            {
                LedgerTransactionId = transactionId, BuildingId = buildingId, PeriodId = period.PeriodId,
                Kind = LedgerTransactionKind.Deposit, Status = LedgerTransactionStatus.Posted,
                IdempotencyKey = "deposit-1", CreatedAtUtc = DateTime.UtcNow
            });
            db.LedgerEntries.Add(new LedgerEntryEntity
            {
                LedgerEntryId = Guid.NewGuid(), LedgerTransactionId = transactionId, PeriodId = period.PeriodId,
                BuildingId = buildingId, ApartmentId = aptId, EntryKind = LedgerEntryKind.Deposit,
                SignedAmount = 50m, CurrencyCode = "EGP", EffectiveAtUtc = DateTime.UtcNow,
                CreatedAtUtc = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        }
        Assert.False(string.IsNullOrEmpty(periodKey));

        var result = await controller.Index();

        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal(50m, (decimal)view.ViewData["PaidThisMonth"]!);
        Assert.Equal(50, (int)view.ViewData["ProgressPercent"]!);
    }

    private ResidentHomeController CreateController(
        Guid? userId = null, string? buildingId = null, string? apartmentId = null)
    {
        var factory = new TestFactory(_options);
        var controller = new ResidentHomeController(
            new TargetWalletReadService(factory),
            new TargetPollsService(factory, new EphemeralDataProtectionProvider()),
            new TargetMaintenanceService(factory),
            new TargetNotificationsService(factory),
            new TenantFeatureEntitlementService(factory));

        var claims = new List<Claim>();
        if (userId.HasValue) claims.Add(new Claim(ClaimTypes.NameIdentifier, userId.Value.ToString("D")));
        claims.Add(new Claim(ClaimTypes.Role, "resident"));
        if (buildingId is not null) claims.Add(new Claim("buildingId", buildingId));
        if (apartmentId is not null) claims.Add(new Claim("apartmentId", apartmentId));

        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType: "TestAuth"))
            }
        };
        return controller;
    }

    private async Task SeedApartmentAsync(string buildingId, string apartmentId, decimal monthlyFee)
    {
        await using var db = new AppDbContext(_options);
        db.Buildings.Add(new BuildingEntity { Id = buildingId, Name = "Test Building", BuildingNumber = "1" });
        db.Apartments.Add(new ApartmentEntity
        {
            BuildingId = buildingId,
            Id = apartmentId,
            Number = 101,
            MonthlyFee = monthlyFee
        });
        await db.SaveChangesAsync();
    }

    private sealed class TestFactory(DbContextOptions<AppDbContext> options) : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(CreateDbContext());
    }
}
