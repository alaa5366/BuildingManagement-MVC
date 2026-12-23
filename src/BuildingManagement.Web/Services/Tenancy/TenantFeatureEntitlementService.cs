using System.Security.Claims;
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

    /// <summary>Resolves the feature set from signed principal claims and persisted building ownership.</summary>
    /// <returns>Null for unrestricted legacy/platform context; an empty or populated set for a tenant context.</returns>
    public async Task<IReadOnlySet<string>?> GetEnabledFeaturesForPrincipalAsync(
        ClaimsPrincipal principal, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(principal);
        var tenantClaim = principal.FindFirst("tenant_id")?.Value;
        if (principal.IsInRole("superadmin") && string.IsNullOrWhiteSpace(tenantClaim))
            return null;

        if (!string.IsNullOrWhiteSpace(tenantClaim))
        {
            if (!Guid.TryParse(tenantClaim, out var tenantId))
                return new HashSet<string>(StringComparer.Ordinal);
            return await GetEnabledFeaturesAsync(tenantId, cancellationToken);
        }

        var buildingId = principal.FindFirst("buildingId")?.Value;
        if (string.IsNullOrWhiteSpace(buildingId))
            return null;

        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        var assignedTenantId = await db.Buildings.AsNoTracking()
            .Where(item => item.Id == buildingId)
            .Select(item => item.TenantId)
            .SingleOrDefaultAsync(cancellationToken);
        return assignedTenantId.HasValue
            ? new HashSet<string>(StringComparer.Ordinal)
            : null;
    }
    /// <summary>Returns all enabled feature keys for one tenant using a single subscription and feature lookup.</summary>
    public async Task<IReadOnlySet<string>> GetEnabledFeaturesAsync(
        Guid tenantId, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        var tenantIsActive = await db.Tenants.AsNoTracking()
            .AnyAsync(item => item.TenantId == tenantId && item.Status == TenantStatus.Active, cancellationToken);
        if (!tenantIsActive)
            return new HashSet<string>(StringComparer.Ordinal);

        var subscription = await db.Subscriptions.AsNoTracking()
            .Where(item => item.TenantId == tenantId)
            .OrderByDescending(item => item.CreatedAtUtc).ThenByDescending(item => item.SubscriptionId)
            .Select(item => new
            {
                item.PlanId,
                item.Status,
                item.CurrentPeriodEndUtc,
                item.TrialEndsAtUtc,
                item.GraceEndsAtUtc
            })
            .FirstOrDefaultAsync(cancellationToken);
        if (subscription is null)
            return new HashSet<string>(StringComparer.Ordinal);

        var now = DateTime.UtcNow;
        var active = subscription.Status switch
        {
            SubscriptionStatus.Trial => subscription.TrialEndsAtUtc > now,
            SubscriptionStatus.Active => subscription.CurrentPeriodEndUtc > now,
            SubscriptionStatus.PastDue => subscription.GraceEndsAtUtc > now,
            _ => false
        };
        if (!active)
            return new HashSet<string>(StringComparer.Ordinal);

        var keys = await db.PlanFeatures.AsNoTracking()
            .Where(item => item.PlanId == subscription.PlanId && item.IsEnabled)
            .Select(item => item.FeatureKey)
            .ToListAsync(cancellationToken);
        return keys.Where(PlanFeatureCatalog.IsKnown).ToHashSet(StringComparer.Ordinal);
    }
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
            .OrderByDescending(item => item.CreatedAtUtc).ThenByDescending(item => item.SubscriptionId)
            .FirstOrDefaultAsync(cancellationToken);
        if (subscription is null)
            return new(false, "SubscriptionMissing", null);

        var now = DateTime.UtcNow;
        var subscriptionActive = subscription.Status switch
        {
            SubscriptionStatus.Trial => subscription.TrialEndsAtUtc > now,
            SubscriptionStatus.Active => subscription.CurrentPeriodEndUtc > now,
            SubscriptionStatus.PastDue => subscription.GraceEndsAtUtc > now,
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
