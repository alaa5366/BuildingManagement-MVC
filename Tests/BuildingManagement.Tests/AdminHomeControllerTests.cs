using System.Security.Claims;
using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using BuildingManagementMvc.ViewModels;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;

namespace BuildingManagement.Tests;

public sealed class AdminHomeControllerTests
{
    private const string BuildingId = "building-1";
    private const string ApartmentId = "apt-1";
    private readonly DbContextOptions<AppDbContext> _options;

    public AdminHomeControllerTests()
    {
        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
    }

    [Fact]
    public async Task Index_WithoutBuildingClaim_ReturnsNotFound()
    {
        var controller = CreateController();

        var result = await controller.Index();

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Index_WhenTheBuildingDoesNotExist_ReturnsNotFound()
    {
        var controller = CreateController(BuildingId);

        var result = await controller.Index();

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Index_WithABuilding_ReturnsTheMapViewModel()
    {
        await SeedBuildingAsync();
        var controller = CreateController(BuildingId);

        var result = await controller.Index();

        var view = Assert.IsType<ViewResult>(result);
        var model = Assert.IsType<BuildingMapViewModels>(view.Model);
        Assert.Equal(BuildingId, model.Building.Id);
        Assert.True((bool)view.ViewData["HasWalletFeature"]!);
        Assert.True((bool)view.ViewData["HasPresenceFeature"]!);
        Assert.True((bool)view.ViewData["HasQrFeature"]!);
        Assert.True((bool)view.ViewData["HasReportsFeature"]!);
        Assert.True((bool)view.ViewData["HasDvrFeature"]!);
        Assert.True((bool)view.ViewData["HasResidentFeature"]!);
        Assert.False(string.IsNullOrEmpty(model.CurrentMonth));
        Assert.Equal(1, model.Stats.AptsCount);
    }

    [Fact]
    public async Task ApartmentDetails_WithoutBuildingClaim_ReturnsUnauthorized()
    {
        var controller = CreateController();

        var result = await controller.ApartmentDetails(ApartmentId);

        Assert.IsType<UnauthorizedResult>(result);
    }

    [Fact]
    public async Task ApartmentDetails_ForAnUnknownApartment_ReturnsNotFound()
    {
        await SeedBuildingAsync();
        var controller = CreateController(BuildingId);

        var result = await controller.ApartmentDetails("missing");

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task ApartmentDetails_ForAnExistingApartment_ReturnsThePartialView()
    {
        await SeedBuildingAsync();
        var controller = CreateController(BuildingId);

        var result = await controller.ApartmentDetails(ApartmentId);

        var partial = Assert.IsType<PartialViewResult>(result);
        Assert.Equal("_ApartmentDetailsModal", partial.ViewName);
        var model = Assert.IsType<ApartmentDetailsVm>(partial.Model);
        Assert.Equal(ApartmentId, model.AptId);
        Assert.Equal(BuildingId, model.BuildingId);
        Assert.True((bool)controller.ViewData["HasWalletFeature"]!);
        Assert.True((bool)controller.ViewData["HasPresenceFeature"]!);
        Assert.True((bool)controller.ViewData["HasQrFeature"]!);
        Assert.True((bool)controller.ViewData["HasInvoicesFeature"]!);
        Assert.True((bool)controller.ViewData["HasWhatsAppFeature"]!);
        Assert.True((bool)controller.ViewData["HasResidentFeature"]!);
    }

    [Fact]
    public async Task Index_ForAResidentWithoutATenantClaim_HidesTenantFeatures()
    {
        // The building belongs to a tenant with an active subscription, but a resident
        // principal carries no tenant_id claim, so every tenant feature fails closed.
        var tenantId = await SeedTenantWithFeaturesAsync("wallet", "presence", "qr_access");
        await SeedBuildingAsync(tenantId);
        var controller = CreateController(BuildingId, role: "resident");

        var result = await controller.Index();

        var view = Assert.IsType<ViewResult>(result);
        var model = Assert.IsType<BuildingMapViewModels>(view.Model);
        Assert.False((bool)view.ViewData["HasWalletFeature"]!);
        Assert.False((bool)view.ViewData["HasPresenceFeature"]!);
        Assert.False((bool)view.ViewData["HasQrFeature"]!);
        Assert.False((bool)view.ViewData["HasReportsFeature"]!);
        Assert.False((bool)view.ViewData["HasDvrFeature"]!);
        Assert.False((bool)view.ViewData["HasResidentFeature"]!);
        Assert.Equal(
            DateTime.UtcNow.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture),
            model.CurrentMonth);
        Assert.Equal(1, model.Stats.AptsCount);
        Assert.Equal(0m, model.Stats.TotalBalance);
    }

    [Fact]
    public async Task Index_WithATenantSubscription_EnablesOnlySubscribedFeatures()
    {
        var tenantId = await SeedTenantWithFeaturesAsync("wallet", "presence");
        await SeedBuildingAsync(tenantId);
        var controller = CreateController(BuildingId, tenantId: tenantId);

        var result = await controller.Index();

        var view = Assert.IsType<ViewResult>(result);
        var model = Assert.IsType<BuildingMapViewModels>(view.Model);
        Assert.True((bool)view.ViewData["HasWalletFeature"]!);
        Assert.True((bool)view.ViewData["HasPresenceFeature"]!);
        Assert.False((bool)view.ViewData["HasQrFeature"]!);
        Assert.False((bool)view.ViewData["HasReportsFeature"]!);
        Assert.False((bool)view.ViewData["HasDvrFeature"]!);
        Assert.False((bool)view.ViewData["HasResidentFeature"]!);
        Assert.False(string.IsNullOrEmpty(model.CurrentMonth));
    }

    [Fact]
    public async Task ApartmentDetails_WhenTheBuildingDoesNotExist_ReturnsNotFound()
    {
        var controller = CreateController("missing-building");

        var result = await controller.ApartmentDetails(ApartmentId);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task ApartmentDetails_WithoutATenantClaim_HidesTenantFeatures()
    {
        var tenantId = await SeedTenantWithFeaturesAsync("wallet", "presence", "invoices");
        await SeedBuildingAsync(tenantId);
        var controller = CreateController(BuildingId);

        var result = await controller.ApartmentDetails(ApartmentId);

        var partial = Assert.IsType<PartialViewResult>(result);
        var model = Assert.IsType<ApartmentDetailsVm>(partial.Model);
        Assert.False((bool)controller.ViewData["HasWalletFeature"]!);
        Assert.False((bool)controller.ViewData["HasPresenceFeature"]!);
        Assert.False((bool)controller.ViewData["HasQrFeature"]!);
        Assert.False((bool)controller.ViewData["HasInvoicesFeature"]!);
        Assert.False((bool)controller.ViewData["HasWhatsAppFeature"]!);
        Assert.False((bool)controller.ViewData["HasResidentFeature"]!);
        Assert.Equal(
            DateTime.UtcNow.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture),
            model.CurrentMonth);
        Assert.Equal(0m, model.Balance);
        Assert.Equal(0, model.PendingDepositsCount);
    }

    [Fact]
    public async Task ApartmentDetails_WithATenantSubscription_EnablesOnlySubscribedFeatures()
    {
        var tenantId = await SeedTenantWithFeaturesAsync("wallet", "invoices", "resident_management");
        await SeedBuildingAsync(tenantId);
        var controller = CreateController(BuildingId, tenantId: tenantId);

        var result = await controller.ApartmentDetails(ApartmentId);

        var partial = Assert.IsType<PartialViewResult>(result);
        var model = Assert.IsType<ApartmentDetailsVm>(partial.Model);
        Assert.True((bool)controller.ViewData["HasWalletFeature"]!);
        Assert.False((bool)controller.ViewData["HasPresenceFeature"]!);
        Assert.False((bool)controller.ViewData["HasQrFeature"]!);
        Assert.True((bool)controller.ViewData["HasInvoicesFeature"]!);
        Assert.False((bool)controller.ViewData["HasWhatsAppFeature"]!);
        Assert.True((bool)controller.ViewData["HasResidentFeature"]!);
        Assert.False(string.IsNullOrEmpty(model.CurrentMonth));
    }

    private AdminHomeController CreateController(string? buildingId = null, string role = "admin", Guid? tenantId = null)
    {
        var factory = new TestDbContextFactory(_options);
        var wallet = new TargetWalletReadService(factory);
        var map = new BuildingMapService(wallet, new PresenceService(factory, NullLogger<PresenceService>.Instance));
        var controller = new AdminHomeController(wallet, map, new TenantFeatureEntitlementService(factory));

        var claims = new List<Claim> { new(ClaimTypes.Role, role) };
        if (buildingId is not null) claims.Add(new Claim("buildingId", buildingId));
        if (tenantId.HasValue) claims.Add(new Claim("tenant_id", tenantId.Value.ToString("D")));
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType: "TestAuth"))
            }
        };
        return controller;
    }

    private async Task SeedBuildingAsync(Guid? tenantId = null)
    {
        await using var db = new AppDbContext(_options);
        db.Buildings.Add(new BuildingEntity { Id = BuildingId, Name = "Tower", BuildingNumber = "1", TenantId = tenantId });
        db.Apartments.Add(new ApartmentEntity
        {
            BuildingId = BuildingId, Id = ApartmentId, Number = 5, Owner = "Owner",
            Phone = "+201000000001", MonthlyFee = 250m
        });
        await db.SaveChangesAsync();
    }

    private async Task<Guid> SeedTenantWithFeaturesAsync(params string[] enabledFeatures)
    {
        var now = DateTime.UtcNow;
        var tenantId = Guid.NewGuid();
        var planId = Guid.NewGuid();
        await using var db = new AppDbContext(_options);
        db.Tenants.Add(new TenantEntity
        {
            TenantId = tenantId, TenantKey = "ADMINHOME-" + Guid.NewGuid().ToString("N")[..8],
            Name = "Admin home tenant", Status = TenantStatus.Active, CreatedAtUtc = now
        });
        db.SubscriptionPlans.Add(new SubscriptionPlanEntity
        {
            PlanId = planId, Code = "ADMINHOME-PLAN-" + Guid.NewGuid().ToString("N")[..8],
            Name = "Admin home plan", CurrencyCode = "EGP", MonthlyPrice = 100m,
            AnnualPrice = 1000m, IsActive = true, CreatedAtUtc = now
        });
        db.Subscriptions.Add(new SubscriptionEntity
        {
            SubscriptionId = Guid.NewGuid(), TenantId = tenantId, PlanId = planId,
            BillingCycle = SubscriptionBillingCycle.Monthly, Status = SubscriptionStatus.Active,
            PriceAmount = 100m, CurrencyCode = "EGP", StartedAtUtc = now,
            CurrentPeriodStartUtc = now.AddDays(-1), CurrentPeriodEndUtc = now.AddDays(29),
            CreatedAtUtc = now
        });
        foreach (var feature in enabledFeatures)
            db.PlanFeatures.Add(new PlanFeatureEntity
            {
                PlanFeatureId = Guid.NewGuid(), PlanId = planId, FeatureKey = feature, IsEnabled = true
            });
        await db.SaveChangesAsync();
        return tenantId;
    }

    private sealed class TestDbContextFactory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(new AppDbContext(options));
    }
}
