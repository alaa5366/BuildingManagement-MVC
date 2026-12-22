using System.Security.Claims;
using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the resident wallet entry guards: the page must resolve the resident's own
/// building/apartment before showing data, and every rejected deposit must redirect
/// with an error instead of writing anything.
/// </summary>
public sealed class ResidentWalletControllerTests
{
    private const string BuildingId = "b1";
    private const string ApartmentId = "a1";

    private readonly DbContextOptions<AppDbContext> _options;
    private readonly TargetWalletReadService _wallet;

    public ResidentWalletControllerTests()
    {
        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase("resident-wallet-" + Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        _wallet = new TargetWalletReadService(new TestDbContextFactory(_options));
    }

    private ResidentWalletController CreateController()
    {
        var controller = new ResidentWalletController(
            _wallet, depositWorkflow: null!, identityResolver: null!);
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString("D")),
            new(ClaimTypes.Role, "resident"),
            new("buildingId", BuildingId),
            new("apartmentId", ApartmentId)
        };
        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, "TestAuth"))
        };
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.TempData = new TempDataDictionary(httpContext, new Mock<ITempDataProvider>().Object);
        return controller;
    }

    private async Task SeedBuildingAsync(bool includeApartment = true)
    {
        await using var db = new AppDbContext(_options);
        db.Buildings.Add(new BuildingEntity { Id = BuildingId, Name = "Tower" });
        db.Floors.Add(new FloorEntity { BuildingId = BuildingId, Id = "f1", Label = "Ground", SortOrder = 0 });
        if (includeApartment)
            db.Apartments.Add(new ApartmentEntity
            {
                BuildingId = BuildingId, Id = ApartmentId, FloorId = "f1", Number = 1, Owner = "Resident"
            });
        var now = DateTime.UtcNow;
        var monthStart = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        db.FinancialPeriods.Add(new FinancialPeriodEntity
        {
            PeriodId = Guid.NewGuid(), BuildingId = BuildingId,
            PeriodKey = monthStart.ToString("yyyy-MM"), TimeZoneId = "UTC",
            Status = FinancialPeriodStatus.Open,
            StartsAtUtc = monthStart, EndsAtUtc = monthStart.AddMonths(1), CreatedAtUtc = now
        });
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task Index_WhenTheBuildingIsMissing_ReturnsNotFound()
    {
        var result = await CreateController().Index(null);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Index_WhenTheApartmentIsMissing_ReturnsNotFound()
    {
        await SeedBuildingAsync(includeApartment: false);

        var result = await CreateController().Index(null);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Index_WhenTheDataExists_ReturnsTheView()
    {
        await SeedBuildingAsync();

        var result = await CreateController().Index(null);

        Assert.IsType<ViewResult>(result);
    }

    [Fact]
    public async Task Index_WithFilters_ReturnsTheFilteredView()
    {
        await SeedBuildingAsync();

        var result = await CreateController().Index(
            null, allMonths: true, fromMonth: "2026-01", toMonth: "2026-12",
            typeFilter: "deposits,failed,pending", statusFilter: "confirmed");

        Assert.IsType<ViewResult>(result);
    }

    [Fact]
    public async Task Index_ForAnAjaxRequest_ReturnsTheStatementPartial()
    {
        await SeedBuildingAsync();
        var controller = CreateController();
        controller.Request.Headers["X-Requested-With"] = "XMLHttpRequest";

        var result = await controller.Index(null);

        Assert.IsType<PartialViewResult>(result);
    }

    [Fact]
    public async Task CreateDeposit_WhenTheBuildingIsMissing_ReturnsNotFound()
    {
        var result = await CreateController().CreateDeposit(
            DateTime.UtcNow.ToString("yyyy-MM"), 10m, null, Guid.NewGuid(), null, null!);

        Assert.IsType<NotFoundResult>(result);
    }

    [Theory]
    [InlineData("not-a-month", 10, 0, 0)]
    [InlineData("{MONTH}", 0, 0, 0)]
    [InlineData("{MONTH}", 1.23456, 0, 0)]
    [InlineData("{MONTH}", 10, 1, 0)]
    [InlineData("{MONTH}", 10, 0, 1)]
    public async Task CreateDeposit_WithInvalidInput_RedirectsWithAnError(
        string month, decimal amount, int emptyCommand, int noteLength)
    {
        await SeedBuildingAsync();
        var controller = CreateController();

        var result = await controller.CreateDeposit(
            month.Replace("{MONTH}", DateTime.UtcNow.ToString("yyyy-MM")),
            amount,
            noteLength > 0 ? new string('n', 1001) : null,
            emptyCommand == 1 ? Guid.Empty : Guid.NewGuid(),
            null, null!);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Index", redirect.ActionName);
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

    private sealed class TestDbContextFactory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(CreateDbContext());
    }
}
