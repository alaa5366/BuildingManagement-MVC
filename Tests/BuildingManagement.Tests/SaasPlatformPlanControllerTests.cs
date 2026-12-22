using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace BuildingManagement.Tests;

public sealed class SaasPlatformPlanControllerTests
{
    private readonly DbContextOptions<AppDbContext> _options;
    private readonly Mock<IAuditLogger> _audit = new();

    public SaasPlatformPlanControllerTests()
    {
        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(warnings => warnings.Ignore(
                Microsoft.EntityFrameworkCore.Diagnostics.InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        _audit.Setup(logger => logger.LogAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<object?>(), It.IsAny<string>()))
            .Returns(Task.CompletedTask);
    }

    [Fact]
    public async Task Plans_ReturnsThePlanCatalog()
    {
        await SeedPlanAsync("BASIC", "Basic", isActive: true);
        var controller = CreateController();

        var result = await controller.Plans(CancellationToken.None);

        var view = Assert.IsType<ViewResult>(result);
        var plans = Assert.IsType<List<SaasPlanListItemVm>>(view.Model);
        Assert.Contains(plans, plan => plan.Code == "BASIC");
    }

    [Fact]
    public async Task CreatePlan_Get_ReturnsTheEditorWithCatalogFeatures()
    {
        var result = CreateController().CreatePlan();

        var view = Assert.IsType<ViewResult>(result);
        var model = Assert.IsType<SaasPlanEditorVm>(view.Model);
        Assert.NotEmpty(model.Features);
        Assert.All(model.Features, feature => Assert.False(string.IsNullOrEmpty(feature.FeatureKey)));
    }

    [Fact]
    public async Task CreatePlan_Post_ValidModel_CreatesThePlanAndRedirects()
    {
        var controller = CreateController();

        var result = await controller.CreatePlan(new SaasPlanEditorVm
        {
            Code = " premium ",
            Name = " Premium Plan ",
            CurrencyCode = "egp",
            MonthlyPrice = 100m,
            AnnualPrice = 1000m,
            MaxUsers = 50,
            MaxBuildings = 20
        }, CancellationToken.None);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(SaasPlatformController.Plans), redirect.ActionName);
        Assert.NotNull(controller.TempData["Success"]);
        _audit.Verify(logger => logger.LogAsync("saas.plan.created", It.IsAny<string?>(),
            It.IsAny<string?>(), It.IsAny<string?>(), "superadmin", It.IsAny<object?>(), It.IsAny<string>()), Times.Once);
        await using var db = new AppDbContext(_options);
        var plan = await db.SubscriptionPlans.SingleAsync();
        Assert.Equal("PREMIUM", plan.Code);
        Assert.Equal("Premium Plan", plan.Name);
        Assert.Equal("EGP", plan.CurrencyCode);
    }

    [Fact]
    public async Task CreatePlan_Post_AnnualPriceAboveTwelveMonths_AddsAModelError()
    {
        var controller = CreateController();

        var result = await controller.CreatePlan(new SaasPlanEditorVm
        {
            Code = "OVER12",
            Name = "Over 12",
            MonthlyPrice = 10m,
            AnnualPrice = 200m
        }, CancellationToken.None);

        Assert.IsType<ViewResult>(result);
        Assert.True(controller.ModelState.ContainsKey("AnnualPrice"));
    }

    [Fact]
    public async Task CreatePlan_Post_DuplicateCode_AddsAModelError()
    {
        await SeedPlanAsync("BASIC", "Basic", isActive: true);
        var controller = CreateController();

        var result = await controller.CreatePlan(new SaasPlanEditorVm
        {
            Code = "basic",
            Name = "Another basic"
        }, CancellationToken.None);

        Assert.IsType<ViewResult>(result);
        Assert.True(controller.ModelState.ContainsKey("Code"));
    }

    [Fact]
    public async Task TogglePlanStatus_TogglesAndRedirects()
    {
        var planId = await SeedPlanAsync("BASIC", "Basic", isActive: true);
        var controller = CreateController();

        var result = await controller.TogglePlanStatus(planId, CancellationToken.None);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(SaasPlatformController.Plans), redirect.ActionName);
        Assert.NotNull(controller.TempData["Success"]);
        await using var db = new AppDbContext(_options);
        Assert.False((await db.SubscriptionPlans.SingleAsync()).IsActive);
    }

    [Fact]
    public async Task TogglePlanStatus_ForAnUnknownPlan_ReturnsNotFound()
    {
        var result = await CreateController().TogglePlanStatus(Guid.NewGuid(), CancellationToken.None);

        Assert.IsType<NotFoundResult>(result);
    }

    private SaasPlatformController CreateController()
    {
        var controller = new SaasPlatformController(
            queries: null!,
            plans: new SaasPlatformPlanService(new TestDbContextFactory(_options)),
            demoRequests: null!,
            provisioning: null!,
            billing: null!,
            memberships: null!,
            tenantStatus: null!,
            subscriptionAdministration: null!,
            audit: _audit.Object,
            logger: NullLogger<SaasPlatformController>.Instance);
        var httpContext = new DefaultHttpContext
        {
            User = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity(new[]
            {
                new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.NameIdentifier,
                    Guid.NewGuid().ToString("D")),
                new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.Role, "superadmin")
            }, authenticationType: "TestAuth"))
        };
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.TempData = new TempDataDictionary(httpContext, new Mock<ITempDataProvider>().Object);
        return controller;
    }

    private async Task<Guid> SeedPlanAsync(string code, string name, bool isActive)
    {
        var planId = Guid.NewGuid();
        await using var db = new AppDbContext(_options);
        db.SubscriptionPlans.Add(new SubscriptionPlanEntity
        {
            PlanId = planId, Code = code, Name = name, CurrencyCode = "EGP",
            MonthlyPrice = 50m, AnnualPrice = 500m, IsActive = isActive,
            CreatedAtUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
        return planId;
    }

    private sealed class TestDbContextFactory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(new AppDbContext(options));
    }
}
