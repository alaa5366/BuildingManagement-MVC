using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace BuildingManagement.Tests;

public sealed class SaasPlatformControllerTests
{
    private readonly DbContextOptions<AppDbContext> _options;

    public SaasPlatformControllerTests()
    {
        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
    }

    [Fact]
    public async Task Index_ReturnsTheTenantPortfolio()
    {
        var tenantId = Guid.NewGuid();
        var planId = Guid.NewGuid();
        await using (var db = new AppDbContext(_options))
        {
            db.Tenants.Add(new TenantEntity
            {
                TenantId = tenantId, TenantKey = "tower-one", Name = "Tower One",
                Status = TenantStatus.Active, CreatedAtUtc = DateTime.UtcNow
            });
            db.Buildings.Add(new BuildingEntity
            {
                Id = "b1", Name = "Tower One", BuildingNumber = "1", TenantId = tenantId
            });
            db.TenantMemberships.Add(new TenantMembershipEntity
            {
                MembershipId = Guid.NewGuid(), TenantId = tenantId, AccountId = Guid.NewGuid(),
                Role = TenantMembershipRole.Owner, Status = TenantMembershipStatus.Active,
                CreatedAtUtc = DateTime.UtcNow
            });
            db.SubscriptionPlans.Add(new SubscriptionPlanEntity
            {
                PlanId = planId, Code = "GROWTH", Name = "Growth", IsActive = true
            });
            db.Subscriptions.Add(new SubscriptionEntity
            {
                SubscriptionId = Guid.NewGuid(), TenantId = tenantId, PlanId = planId,
                Status = SubscriptionStatus.Active, BillingCycle = SubscriptionBillingCycle.Monthly,
                CurrentPeriodEndUtc = new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                CreatedAtUtc = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        }
        var controller = CreateController();

        var result = await controller.Index(CancellationToken.None);

        var view = Assert.IsType<ViewResult>(result);
        var model = Assert.IsType<SaasPlatformIndexVm>(view.Model);
        var tenant = Assert.Single(model.Tenants);
        Assert.Equal(tenantId, tenant.TenantId);
        Assert.Equal("Tower One", tenant.Name);
        Assert.Equal("Active", tenant.Status);
        Assert.Equal(1, tenant.BuildingCount);
        Assert.Equal(1, tenant.MembershipCount);
        Assert.Equal("Growth", tenant.PlanName);
        Assert.Equal("Active", tenant.SubscriptionStatus);
        Assert.Equal(new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc), tenant.PeriodEndsAtUtc);
    }

    [Fact]
    public async Task Index_WithoutTenants_ReturnsAnEmptyOverview()
    {
        var result = await CreateController().Index(CancellationToken.None);

        var view = Assert.IsType<ViewResult>(result);
        var model = Assert.IsType<SaasPlatformIndexVm>(view.Model);
        Assert.Empty(model.Tenants);
    }

    private SaasPlatformController CreateController() => new(
        new SaasPlatformQueryService(new TestDbContextFactory(_options)),
        plans: null!,
        demoRequests: null!,
        provisioning: null!,
        billing: null!,
        memberships: null!,
        tenantStatus: null!,
        subscriptionAdministration: null!,
        audit: null!,
        logger: NullLogger<SaasPlatformController>.Instance);

    private sealed class TestDbContextFactory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(new AppDbContext(options));
    }
}
