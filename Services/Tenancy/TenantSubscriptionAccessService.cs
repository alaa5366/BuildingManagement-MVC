using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace BuildingManagementMvc.Services;

/// <summary>Effective access mode for a tenant subscription.</summary>
public sealed record TenantSubscriptionAccessDecision(bool ReadOnly, string Reason, DateTime? GraceEndsAtUtc);

/// <summary>
/// Evaluates tenant subscription entitlement from persisted subscription dates and status.
/// Expired tenants remain readable; this service never deletes customer data.
/// </summary>
public sealed class TenantSubscriptionAccessService
{
    private readonly IDbContextFactory<BuildingManagementMvc.Data.AppDbContext> _dbFactory;
    private readonly IMemoryCache _cache;
    private readonly bool _readOnlyDuringGrace;

    /// <summary>Initializes tenant subscription access evaluation.</summary>
    public TenantSubscriptionAccessService(
        IDbContextFactory<BuildingManagementMvc.Data.AppDbContext> dbFactory,
        IMemoryCache cache,
        IConfiguration configuration)
    {
        _dbFactory = dbFactory;
        _cache = cache;
        _readOnlyDuringGrace = configuration.GetValue("Saas:ReadOnlyDuringGrace", true);
    }

    /// <summary>Invalidates the cached entitlement after a payment or lifecycle transition.</summary>
    public void Invalidate(Guid tenantId) => _cache.Remove("saas:tenant-access:" + tenantId.ToString("N"));

    /// <summary>Returns the cached effective access decision for one tenant.</summary>
    public async Task<TenantSubscriptionAccessDecision> EvaluateAsync(
        Guid tenantId, CancellationToken cancellationToken = default)
    {
        var cacheKey = "saas:tenant-access:" + tenantId.ToString("N");
        if (_cache.TryGetValue(cacheKey, out TenantSubscriptionAccessDecision? cached) && cached is not null)
            return cached;

        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        var tenant = await db.Tenants.AsNoTracking()
            .SingleOrDefaultAsync(item => item.TenantId == tenantId, cancellationToken);
        if (tenant is null || tenant.Status != BuildingManagementMvc.Data.Entities.TenantStatus.Active)
            return Cache(new TenantSubscriptionAccessDecision(true, "TenantUnavailable", null));

        var subscription = await db.Subscriptions.AsNoTracking()
             .Where(item => item.TenantId == tenantId)
            .OrderByDescending(item => item.CreatedAtUtc).ThenByDescending(item => item.SubscriptionId)
            .FirstOrDefaultAsync(cancellationToken);
        if (subscription is null)
            return Cache(new TenantSubscriptionAccessDecision(true, "SubscriptionMissing", null));

        var now = DateTime.UtcNow;
        var decision = subscription.Status switch
        {
            BuildingManagementMvc.Data.Entities.SubscriptionStatus.Trial when subscription.TrialEndsAtUtc > now =>
                new TenantSubscriptionAccessDecision(false, "TrialActive", null),
            BuildingManagementMvc.Data.Entities.SubscriptionStatus.Active when subscription.CurrentPeriodEndUtc > now =>
                new TenantSubscriptionAccessDecision(false, "SubscriptionActive", null),
            BuildingManagementMvc.Data.Entities.SubscriptionStatus.PastDue when subscription.GraceEndsAtUtc > now =>
                new TenantSubscriptionAccessDecision(_readOnlyDuringGrace, "PaymentGracePeriod", subscription.GraceEndsAtUtc),
            BuildingManagementMvc.Data.Entities.SubscriptionStatus.Suspended =>
                new TenantSubscriptionAccessDecision(true, "SubscriptionSuspended", subscription.GraceEndsAtUtc),
            BuildingManagementMvc.Data.Entities.SubscriptionStatus.Cancelled =>
                new TenantSubscriptionAccessDecision(true, "SubscriptionCancelled", null),
            _ => new TenantSubscriptionAccessDecision(true, "SubscriptionExpired", subscription.GraceEndsAtUtc)
        };
        return Cache(decision);

        TenantSubscriptionAccessDecision Cache(TenantSubscriptionAccessDecision value)
        {
            _cache.Set(cacheKey, value, TimeSpan.FromSeconds(10));
            return value;
        }
    }
}
