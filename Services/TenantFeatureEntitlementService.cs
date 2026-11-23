using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagementMvc.Services;

/// <summary>Evaluates a tenant's current plan feature grants. Unknown and unconfigured features fail closed.</summary>
public sealed class TenantFeatureEntitlementService
{
    private readonly IDbContextFactory<AppDbContext> _dbFactory;

    /// <summary>Initializes the tenant feature entitlement evaluator.</summary>
    public TenantFeatureEntitlementService(IDbContextFactory<AppDbContext> dbFactory) => _dbFactory = dbFactory;

    /// <summary>Evaluates one known feature against the tenant's latest active subscription.</summary>
    public async Task<TenantFeatureDecision> EvaluateAsync(
        Guid tenantId, string featureKey, CancellationToken cancellationToken = default)
    {
        if (!PlanFeatureCatalog.IsKnown(featureKey))
            return new(false, "UnknownFeature", null);

        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        var tenant = await db.Tenants.AsNoTracking()
            .SingleOrDefaultAsync(item => item.TenantId == tenantId, cancellationToken);
        if (tenant is null || tenant.Status != TenantStatus.Active)
            return new(false, "TenantUnavailable", null);

        var subscription = await db.Subscriptions.AsNoTracking()
            .Where(item => item.TenantId == tenantId)
            .OrderByDescending(item => item.CreatedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);
        if (subscription is null)
            return new(false, "SubscriptionMissing", null);

        var now = DateTime.UtcNow;
        var subscriptionActive = subscription.Status switch
        {
            SubscriptionStatus.Trial => subscription.TrialEndsAtUtc > now,
            SubscriptionStatus.Active => subscription.CurrentPeriodEndUtc > now,
            _ => false
        };
        if (!subscriptionActive)
            return new(false, "SubscriptionNotActive", null);

        var feature = await db.PlanFeatures.AsNoTracking()
            .SingleOrDefaultAsync(item => item.PlanId == subscription.PlanId &&
                item.FeatureKey == featureKey, cancellationToken);
        if (feature is null || !feature.IsEnabled)
            return new(false, "FeatureNotIncluded", feature?.LimitValue);

        return new(true, "FeatureIncluded", feature.LimitValue);
    }
}

/// <summary>Effective decision for a single tenant feature entitlement.</summary>
public sealed record TenantFeatureDecision(bool Enabled, string Reason, int? LimitValue);
