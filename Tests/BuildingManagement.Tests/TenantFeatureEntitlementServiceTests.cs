using System.Security.Claims;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace BuildingManagement.Tests;

public sealed class TenantFeatureEntitlementServiceTests
{
    private sealed class Factory : IDbContextFactory<AppDbContext>
    {
        private readonly DbContextOptions<AppDbContext> _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;

        public AppDbContext CreateDbContext() => new(_options);
        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new AppDbContext(_options));
    }

    private static async Task<(Guid TenantId, Guid PlanId)> SeedAsync(
        Factory factory, bool featureEnabled, SubscriptionStatus status = SubscriptionStatus.Active)
    {
        var now = DateTime.UtcNow;
        var tenantId = Guid.NewGuid();
        var planId = Guid.NewGuid();
        await using var db = factory.CreateDbContext();
        db.Tenants.Add(new TenantEntity
        {
            TenantId = tenantId, TenantKey = "FEATURE-" + Guid.NewGuid().ToString("N")[..8],
            Name = "Feature tenant", Status = TenantStatus.Active, CreatedAtUtc = now
        });
        db.SubscriptionPlans.Add(new SubscriptionPlanEntity
        {
            PlanId = planId, Code = "FEATURE-PLAN-" + Guid.NewGuid().ToString("N")[..8],
            Name = "Feature plan", CurrencyCode = "EGP", MonthlyPrice = 100m,
            AnnualPrice = 1000m, IsActive = true, CreatedAtUtc = now
        });
        db.Subscriptions.Add(new SubscriptionEntity
        {
            SubscriptionId = Guid.NewGuid(), TenantId = tenantId, PlanId = planId,
            BillingCycle = SubscriptionBillingCycle.Monthly, Status = status,
            PriceAmount = 100m, CurrencyCode = "EGP", StartedAtUtc = now,
            CurrentPeriodStartUtc = now.AddDays(-1), CurrentPeriodEndUtc = now.AddDays(29),
            TrialStartedAtUtc = null, TrialEndsAtUtc = null,
            GraceEndsAtUtc = status == SubscriptionStatus.PastDue ? now.AddDays(3) : null, CreatedAtUtc = now
        });
        db.PlanFeatures.Add(new PlanFeatureEntity
        {
            PlanFeatureId = Guid.NewGuid(), PlanId = planId,
            FeatureKey = "maintenance", IsEnabled = featureEnabled, LimitValue = null
        });
        await db.SaveChangesAsync();
        return (tenantId, planId);
    }

    [Fact]
    public async Task Enabled_feature_is_granted_for_active_subscription()
    {
        var factory = new Factory();
        var seed = await SeedAsync(factory, featureEnabled: true);
        var service = new TenantFeatureEntitlementService(factory);

        var result = await service.EvaluateAsync(seed.TenantId, "maintenance");

        Assert.True(result.Enabled);
        Assert.Equal("FeatureIncluded", result.Reason);
    }

    [Fact]
    public async Task Disabled_feature_is_denied()
    {
        var factory = new Factory();
        var seed = await SeedAsync(factory, featureEnabled: false);
        var service = new TenantFeatureEntitlementService(factory);

        var result = await service.EvaluateAsync(seed.TenantId, "maintenance");

        Assert.False(result.Enabled);
        Assert.Equal("FeatureNotIncluded", result.Reason);
    }

    [Fact]
    public async Task Unknown_feature_key_fails_closed()
    {
        var factory = new Factory();
        var seed = await SeedAsync(factory, featureEnabled: true);
        var service = new TenantFeatureEntitlementService(factory);

        var result = await service.EvaluateAsync(seed.TenantId, "unregistered_feature");

        Assert.False(result.Enabled);
        Assert.Equal("UnknownFeature", result.Reason);
    }

    [Fact]
    public async Task Assigned_building_without_tenant_claim_hides_all_tenant_features()
    {
        var factory = new Factory();
        await using (var db = factory.CreateDbContext())
        {
            db.Buildings.Add(new BuildingEntity
            {
                Id = "assigned-building", BuildingNumber = "QA-ASSIGNED", Name = "Assigned",
                DataVersion = "1", TenantId = Guid.NewGuid()
            });
            await db.SaveChangesAsync();
        }

        var principal = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim("buildingId", "assigned-building"), new Claim(ClaimTypes.Role, "admin")
        }, "test"));
        var result = await new TenantFeatureEntitlementService(factory)
            .GetEnabledFeaturesForPrincipalAsync(principal);

        Assert.NotNull(result);
        Assert.Empty(result);
    }

    [Fact]
    public async Task Legacy_unassigned_building_keeps_unrestricted_feature_visibility()
    {
        var factory = new Factory();
        await using (var db = factory.CreateDbContext())
        {
            db.Buildings.Add(new BuildingEntity
            {
                Id = "legacy-menu-building", BuildingNumber = "QA-LEGACY", Name = "Legacy",
                DataVersion = "1", TenantId = null
            });
            await db.SaveChangesAsync();
        }

        var principal = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim("buildingId", "legacy-menu-building"), new Claim(ClaimTypes.Role, "admin")
        }, "test"));
        var result = await new TenantFeatureEntitlementService(factory)
            .GetEnabledFeaturesForPrincipalAsync(principal);

        Assert.Null(result);
    }
    [Fact]
    public async Task Past_due_subscription_inside_grace_retains_read_only_feature_visibility()
    {
        var factory = new Factory();
        var seed = await SeedAsync(factory, featureEnabled: true, SubscriptionStatus.PastDue);
        var service = new TenantFeatureEntitlementService(factory);

        var decision = await service.EvaluateAsync(seed.TenantId, "maintenance");
        var enabledFeatures = await service.GetEnabledFeaturesAsync(seed.TenantId);

        Assert.True(decision.Enabled);
        Assert.Contains("maintenance", enabledFeatures);
    }
    [Fact]
    public async Task Expired_subscription_does_not_grant_enabled_feature()
    {
        var factory = new Factory();
        var seed = await SeedAsync(factory, featureEnabled: true, SubscriptionStatus.Expired);
        var service = new TenantFeatureEntitlementService(factory);

        var result = await service.EvaluateAsync(seed.TenantId, "maintenance");

        Assert.False(result.Enabled);
        Assert.Equal("SubscriptionNotActive", result.Reason);
    }
}
