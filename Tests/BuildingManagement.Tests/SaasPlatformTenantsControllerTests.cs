using System.Security.Claims;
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

public sealed class SaasPlatformTenantsControllerTests
{
    private readonly DbContextOptions<AppDbContext> _options;

    public SaasPlatformTenantsControllerTests()
    {
        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(warnings => warnings.Ignore(
                Microsoft.EntityFrameworkCore.Diagnostics.InMemoryEventId.TransactionIgnoredWarning))
            .Options;
    }

    [Fact]
    public async Task CreateTenant_Get_ReturnsTheProvisionFormWithOptions()
    {
        await SeedPlanAsync();
        await SeedUnassignedBuildingAsync();

        var result = await CreateController().CreateTenant(CancellationToken.None);

        var view = Assert.IsType<ViewResult>(result);
        var model = Assert.IsType<SaasTenantProvisionVm>(view.Model);
        Assert.Single(model.PlanOptions);
        Assert.Single(model.BuildingOptions);
        Assert.Empty(model.OwnerOptions);
    }

    [Fact]
    public async Task CreateTenant_Post_WithInvalidModelState_ReturnsTheForm()
    {
        await SeedPlanAsync();
        await SeedUnassignedBuildingAsync();
        var controller = CreateController();
        controller.ModelState.AddModelError(nameof(SaasTenantProvisionVm.TenantKey), "required");

        var result = await controller.CreateTenant(new SaasTenantProvisionVm(), CancellationToken.None);

        var view = Assert.IsType<ViewResult>(result);
        var model = Assert.IsType<SaasTenantProvisionVm>(view.Model);
        Assert.Single(model.PlanOptions);
    }

    [Fact]
    public async Task Details_ForAnUnknownTenant_ReturnsNotFound()
    {
        var result = await CreateController().Details(Guid.NewGuid(), CancellationToken.None);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Details_ForAnExistingTenant_ReturnsTheTenantDetails()
    {
        var tenantId = await SeedTenantAsync();

        var result = await CreateController().Details(tenantId, CancellationToken.None);

        var view = Assert.IsType<ViewResult>(result);
        var model = Assert.IsType<SaasTenantDetailsVm>(view.Model);
        Assert.Equal(tenantId, model.TenantId);
        Assert.Equal("Tower Tenant", model.Name);
    }

    [Fact]
    public async Task SetTenantStatus_WithoutAnActorClaim_IsForbidden()
    {
        var result = await CreateController(actor: false).SetTenantStatus(
            Guid.NewGuid(), TenantStatus.Suspended, "a long enough reason", CancellationToken.None);

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task SetTenantStatus_WithAnUnsupportedStatus_RedirectsWithAnError()
    {
        var tenantId = await SeedTenantAsync();
        var controller = CreateController();

        var result = await controller.SetTenantStatus(
            tenantId, TenantStatus.Provisioning, "a long enough reason", CancellationToken.None);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(SaasPlatformController.Details), redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task ExtendSubscriptions_WithoutAnActorClaim_IsForbidden()
    {
        var result = await CreateController(actor: false).ExtendSubscriptions(
            new List<Guid> { Guid.NewGuid() }, 30, "extend reason", null, CancellationToken.None);

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task ExtendSubscriptions_WithInvalidRequest_RedirectsWithAnError()
    {
        var controller = CreateController();

        var result = await controller.ExtendSubscriptions(
            new List<Guid> { Guid.NewGuid() }, 0, "extend reason", null, CancellationToken.None);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(SaasPlatformController.Index), redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task ExtendSubscriptions_WithAReturnTenant_RedirectsToTheDetailsPage()
    {
        var tenantId = await SeedTenantAsync();
        var controller = CreateController();

        var result = await controller.ExtendSubscriptions(
            new List<Guid> { tenantId }, 30, "extend reason", tenantId, CancellationToken.None);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(SaasPlatformController.Details), redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task CreateTenant_Post_WithoutAnActorClaim_IsForbidden()
    {
        var model = new SaasTenantProvisionVm
        {
            TenantKey = "TOWER",
            Name = "Tower Tenant",
            OwnerAccountId = Guid.NewGuid(),
            PlanId = Guid.NewGuid()
        };

        var result = await CreateController(actor: false).CreateTenant(model, CancellationToken.None);

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task CreateTenant_Post_WhenProvisioningRejectsTheRequest_ReturnsTheFormWithTheMappedError()
    {
        await SeedPlanAsync();
        await SeedUnassignedBuildingAsync();
        var controller = CreateController(provisioning: new TenantProvisioningService(
            new TestDbContextFactory(_options), NullLogger<TenantProvisioningService>.Instance));

        var result = await controller.CreateTenant(new SaasTenantProvisionVm
        {
            TenantKey = "x",
            Name = "X",
            OwnerAccountId = Guid.NewGuid(),
            PlanId = Guid.NewGuid()
        }, CancellationToken.None);

        var view = Assert.IsType<ViewResult>(result);
        var model = Assert.IsType<SaasTenantProvisionVm>(view.Model);
        Assert.Contains(controller.ModelState.Values.SelectMany(entry => entry.Errors),
            error => error.ErrorMessage == "The submitted tenant details are invalid.");
        Assert.Single(model.PlanOptions);
        Assert.Single(model.BuildingOptions);
    }

    [Fact]
    public async Task SetTenantStatus_WithAReasonThatIsTooShort_RedirectsWithTheReasonError()
    {
        var tenantId = Guid.NewGuid();
        var controller = CreateController();

        var result = await controller.SetTenantStatus(
            tenantId, TenantStatus.Suspended, "short", CancellationToken.None);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(SaasPlatformController.Details), redirect.ActionName);
        Assert.Equal(tenantId, Assert.IsType<Guid>(redirect.RouteValues!["id"]));
        Assert.Equal("Enter a reason of at least 10 characters (maximum 500).",
            Assert.IsType<string>(controller.TempData["Error"]));
    }

    [Fact]
    public async Task SetTenantStatus_SuspendingAnAlreadySuspendedTenant_RedirectsWithTheAlreadyInStateError()
    {
        var actorId = Guid.NewGuid();
        await SeedPlatformSuperAdminAsync(actorId);
        var tenantId = await SeedTenantAsync(TenantStatus.Suspended);
        var controller = CreateController(actorId: actorId);

        var result = await controller.SetTenantStatus(
            tenantId, TenantStatus.Suspended, "a long enough reason", CancellationToken.None);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(SaasPlatformController.Details), redirect.ActionName);
        Assert.Equal("The tenant is already in the requested state.",
            Assert.IsType<string>(controller.TempData["Error"]));
    }

    [Fact]
    public async Task SetTenantStatus_ResumingAnArchivedTenant_RedirectsWithTheArchivedError()
    {
        var actorId = Guid.NewGuid();
        await SeedPlatformSuperAdminAsync(actorId);
        var tenantId = await SeedTenantAsync(TenantStatus.Archived);
        var controller = CreateController(actorId: actorId);

        var result = await controller.SetTenantStatus(
            tenantId, TenantStatus.Active, "a long enough reason", CancellationToken.None);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(SaasPlatformController.Details), redirect.ActionName);
        Assert.Equal("Archived tenants cannot be reactivated through this workflow.",
            Assert.IsType<string>(controller.TempData["Error"]));
    }

    private SaasPlatformController CreateController(
        bool actor = true,
        Guid? actorId = null,
        TenantProvisioningService? provisioning = null)
    {
        var factory = new TestDbContextFactory(_options);
        var controller = new SaasPlatformController(
            queries: new SaasPlatformQueryService(factory),
            plans: null!,
            demoRequests: null!,
            provisioning: provisioning!,
            billing: null!,
            memberships: null!,
            tenantStatus: new TenantPlatformStatusService(factory, NullLogger<TenantPlatformStatusService>.Instance),
            subscriptionAdministration: new TenantSubscriptionAdministrationService(factory),
            audit: null!,
            logger: NullLogger<SaasPlatformController>.Instance);
        var claims = new List<Claim> { new(ClaimTypes.Role, "superadmin") };
        if (actor) claims.Add(new Claim(ClaimTypes.NameIdentifier, (actorId ?? Guid.NewGuid()).ToString("D")));
        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType: "TestAuth"))
        };
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.TempData = new TempDataDictionary(httpContext, new Mock<ITempDataProvider>().Object);
        return controller;
    }

    private async Task SeedPlanAsync()
    {
        await using var db = new AppDbContext(_options);
        db.SubscriptionPlans.Add(new SubscriptionPlanEntity
        {
            PlanId = Guid.NewGuid(), Code = "GROWTH", Name = "Growth", CurrencyCode = "EGP",
            MonthlyPrice = 100m, IsActive = true, CreatedAtUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
    }

    private async Task SeedUnassignedBuildingAsync()
    {
        await using var db = new AppDbContext(_options);
        db.Buildings.Add(new BuildingEntity { Id = "free-building", Name = "Free Tower", BuildingNumber = "9" });
        await db.SaveChangesAsync();
    }

    private async Task<Guid> SeedTenantAsync(TenantStatus status = TenantStatus.Active)
    {
        var tenantId = Guid.NewGuid();
        await using var db = new AppDbContext(_options);
        db.Tenants.Add(new TenantEntity
        {
            TenantId = tenantId, TenantKey = "tower", Name = "Tower Tenant",
            Status = status, CreatedAtUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
        return tenantId;
    }

    private async Task SeedPlatformSuperAdminAsync(Guid accountId)
    {
        await using var db = new AppDbContext(_options);
        var personId = Guid.NewGuid();
        var now = DateTime.UtcNow;
        db.Persons.Add(new PersonEntity
        {
            PersonId = personId, DisplayName = "Platform Operator", CreatedAtUtc = now
        });
        db.UserAccounts.Add(new UserAccountEntity
        {
            AccountId = accountId, PersonId = personId, AccountStatus = 1,
            SecurityStamp = "platform-stamp", CreatedAtUtc = now
        });
        db.RoleDefinitions.Add(new RoleDefinitionEntity
        {
            RoleKey = "superadmin", DisplayName = "Platform SuperAdmin",
            IsSystemRole = true, IsActive = true
        });
        db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
        {
            RoleAssignmentId = Guid.NewGuid(), AccountId = accountId, RoleKey = "superadmin",
            ScopeType = 0, ValidFromUtc = now.AddDays(-1), GrantedAtUtc = now.AddDays(-1)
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
