using System.Security.Claims;
using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace BuildingManagement.Tests;

public sealed class WalletControllerTests
{
    private const string BuildingId = "building-1";
    private readonly DbContextOptions<AppDbContext> _options;

    public WalletControllerTests()
    {
        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
    }

    [Fact]
    public async Task Index_WhenTheBuildingDoesNotExist_ReturnsNotFound()
    {
        var result = await CreateController().Index(null);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Index_ReturnsTheWalletViewWithBalancesAndTotals()
    {
        await SeedBuildingAsync();
        await SeedLedgerAsync(new DateTime(2026, 12, 10, 0, 0, 0, DateTimeKind.Utc), -50m);
        var controller = CreateController();

        var result = await controller.Index("2026-12");

        var view = Assert.IsType<ViewResult>(result);
        Assert.Null(view.Model);
        Assert.NotNull(controller.ViewBag.Building);
        Assert.Equal("2026-12", controller.ViewBag.Month);
        Assert.NotNull(controller.ViewBag.Balances);
        Assert.NotNull(controller.ViewBag.Pending);
        Assert.NotNull(controller.ViewBag.DepositHistory);
        Assert.NotNull(controller.ViewBag.Totals);
        var routeValues = Assert.IsType<Dictionary<string, string?>>(controller.ViewBag.RouteValues);
        Assert.Equal("2026-12", routeValues["month"]);
    }

    [Fact]
    public async Task Index_WithAnInvalidMonth_RedirectsWithAnError()
    {
        await SeedBuildingAsync();
        var controller = CreateController();

        var result = await controller.Index("2026-13");

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(WalletController.Index), redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task ConfirmDeposit_WithAnInvalidDepositId_RedirectsWithAnError()
    {
        await SeedBuildingAsync();
        var controller = CreateController();

        var result = await controller.ConfirmDeposit("2026-12", "not-a-guid");

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(WalletController.Index), redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task CancelDeposit_WithAnInvalidDepositId_RedirectsWithAnError()
    {
        await SeedBuildingAsync();
        var controller = CreateController();

        var result = await controller.CancelDeposit("2026-12", "not-a-guid", "reason");

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(WalletController.Index), redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task CancelDeposit_WithoutAReason_RedirectsWithAnError()
    {
        await SeedBuildingAsync();
        var controller = CreateController();

        var result = await controller.CancelDeposit("2026-12", Guid.NewGuid().ToString("D"), "  ");

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(WalletController.Index), redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task UpdateDeposit_WithAnInvalidDepositId_RedirectsWithAnError()
    {
        await SeedBuildingAsync();
        var controller = CreateController();

        var result = await controller.UpdateDeposit("2026-12", "not-a-guid", 10m, null, null);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(WalletController.Index), redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task Receipt_WithoutAStoredReceipt_ReturnsNotFound()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Cloudinary:CloudName"] = "test",
                ["Cloudinary:ApiKey"] = "test",
                ["Cloudinary:ApiSecret"] = "test"
            })
            .Build();
        var receiptAccess = new WalletReceiptAccessService(
            new TestDbContextFactory(_options),
            new CloudinaryService(configuration, NullLogger<CloudinaryService>.Instance));

        var result = await CreateController().Receipt(Guid.NewGuid(), receiptAccess);

        Assert.IsType<NotFoundResult>(result);
    }

    private WalletController CreateController()
    {
        var factory = new TestDbContextFactory(_options);
        var controller = new WalletController(
            depositWorkflow: null!,
            targetWallet: new TargetWalletReadService(factory),
            identityResolver: null!,
            adjustmentWorkflow: null!,
            targetNotifications: null!,
            logger: NullLogger<WalletController>.Instance);
        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString("D")),
                new Claim(ClaimTypes.Role, "admin"),
                new Claim("buildingId", BuildingId)
            }, authenticationType: "TestAuth"))
        };
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.TempData = new TempDataDictionary(httpContext, new Mock<ITempDataProvider>().Object);
        return controller;
    }

    private async Task SeedBuildingAsync()
    {
        await using var db = new AppDbContext(_options);
        db.Buildings.Add(new BuildingEntity { Id = BuildingId, Name = "Tower", BuildingNumber = "1" });
        db.Floors.Add(new FloorEntity { BuildingId = BuildingId, Id = "floor-1", Label = "Ground", SortOrder = 0 });
        db.Apartments.Add(new ApartmentEntity
        {
            BuildingId = BuildingId, Id = "apt-1", Number = 1, FloorId = "floor-1", MonthlyFee = 100m
        });
        await db.SaveChangesAsync();
    }

    private async Task SeedLedgerAsync(DateTime periodStart, decimal amount)
    {
        var periodId = Guid.NewGuid();
        var transactionId = Guid.NewGuid();
        await using var db = new AppDbContext(_options);
        db.FinancialPeriods.Add(new FinancialPeriodEntity
        {
            PeriodId = periodId, BuildingId = BuildingId, PeriodKey = "2026-12",
            TimeZoneId = "Africa/Cairo", Status = FinancialPeriodStatus.Open,
            StartsAtUtc = periodStart.AddMonths(-1), EndsAtUtc = periodStart.AddMonths(1),
            CreatedAtUtc = periodStart
        });
        db.LedgerTransactions.Add(new LedgerTransactionEntity
        {
            LedgerTransactionId = transactionId, BuildingId = BuildingId, PeriodId = periodId,
            Kind = LedgerTransactionKind.MonthlyCharge, Status = LedgerTransactionStatus.Posted,
            IdempotencyKey = "charge-1", CreatedAtUtc = periodStart
        });
        db.LedgerEntries.Add(new LedgerEntryEntity
        {
            LedgerEntryId = Guid.NewGuid(), LedgerTransactionId = transactionId, PeriodId = periodId,
            BuildingId = BuildingId, ApartmentId = "apt-1", EntryKind = LedgerEntryKind.MonthlyCharge,
            SignedAmount = amount, CurrencyCode = "EGP", EffectiveAtUtc = periodStart,
            CreatedAtUtc = periodStart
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
