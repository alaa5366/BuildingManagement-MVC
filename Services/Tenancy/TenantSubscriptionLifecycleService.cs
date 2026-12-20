using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagementMvc.Services;

/// <summary>
/// Periodically advances trial and paid subscriptions without deleting tenant data.
/// Trial expiry becomes read-only; paid expiry enters a configurable read-only grace period.
/// </summary>
public sealed class TenantSubscriptionLifecycleService : BackgroundService
{
    private readonly IDbContextFactory<AppDbContext> _dbFactory;
    private readonly ILogger<TenantSubscriptionLifecycleService> _logger;
    private readonly int _gracePeriodDays;
    private readonly TimeSpan _interval;

    /// <summary>Initializes the tenant subscription lifecycle worker.</summary>
    public TenantSubscriptionLifecycleService(
        IDbContextFactory<AppDbContext> dbFactory,
        IConfiguration configuration,
        ILogger<TenantSubscriptionLifecycleService> logger)
    {
        _dbFactory = dbFactory;
        _logger = logger;
        _gracePeriodDays = Math.Clamp(configuration.GetValue("Saas:GracePeriodDays", 7), 0, 90);
        _interval = TimeSpan.FromHours(Math.Clamp(configuration.GetValue("Saas:LifecycleIntervalHours", 1), 1, 24));
    }

    /// <summary>Runs the lifecycle cycle immediately and then on the configured interval.</summary>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProcessLifecycleAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Tenant subscription lifecycle cycle failed.");
            }

            try
            {
                await Task.Delay(_interval, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }

    /// <summary>Advances all due tenant subscriptions and their license status in one database save.</summary>
    public async Task<int> ProcessLifecycleAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        var now = DateTime.UtcNow;
        var subscriptions = await db.Subscriptions
            .Where(item => item.Status == SubscriptionStatus.Trial ||
                item.Status == SubscriptionStatus.Active ||
                item.Status == SubscriptionStatus.PastDue)
            .ToListAsync(cancellationToken);
        if (subscriptions.Count == 0) return 0;

        var changed = 0;
        foreach (var subscription in subscriptions)
        {
            string? eventType = null;
            if (subscription.Status == SubscriptionStatus.Trial &&
                subscription.TrialEndsAtUtc.HasValue && subscription.TrialEndsAtUtc.Value <= now)
            {
                subscription.Status = SubscriptionStatus.Expired;
                subscription.GraceEndsAtUtc = null;
                eventType = "Subscription.TrialExpired";
                await ExpireLicenseAsync(db, subscription, now, cancellationToken);
            }
            else if (subscription.Status == SubscriptionStatus.Active &&
                subscription.CurrentPeriodEndUtc <= now)
            {
                subscription.GraceEndsAtUtc = subscription.CurrentPeriodEndUtc.AddDays(_gracePeriodDays);
                if (_gracePeriodDays == 0 || subscription.GraceEndsAtUtc <= now)
                {
                    subscription.Status = SubscriptionStatus.Expired;
                    eventType = "Subscription.Expired";
                    await ExpireLicenseAsync(db, subscription, now, cancellationToken);
                }
                else
                {
                    subscription.Status = SubscriptionStatus.PastDue;
                    eventType = "Subscription.EnteredReadOnlyGracePeriod";
                }
            }
            else if (subscription.Status == SubscriptionStatus.PastDue &&
                subscription.GraceEndsAtUtc.HasValue && subscription.GraceEndsAtUtc.Value <= now)
            {
                subscription.Status = SubscriptionStatus.Expired;
                eventType = "Subscription.GracePeriodExpired";
                await ExpireLicenseAsync(db, subscription, now, cancellationToken);
            }

            if (eventType is null) continue;
            changed++;
            db.TenantAuditEvents.Add(new TenantAuditEventEntity
            {
                TenantAuditEventId = Guid.NewGuid(),
                TenantId = subscription.TenantId,
                ActorAccountId = null,
                OccurredAtUtc = now,
                EventType = eventType,
                ResourceType = "Subscription",
                ResourceReference = subscription.SubscriptionId.ToString("D"),
                CorrelationId = Guid.NewGuid().ToString("N")
            });
        }

        if (changed > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
            _logger.LogInformation("Tenant subscription lifecycle advanced {ChangedCount} subscriptions.", changed);
        }
        return changed;
    }

    private static async Task ExpireLicenseAsync(
        AppDbContext db, SubscriptionEntity subscription, DateTime now, CancellationToken cancellationToken)
    {
        var license = await db.Licenses.SingleOrDefaultAsync(item =>
            item.TenantId == subscription.TenantId &&
            item.SubscriptionId == subscription.SubscriptionId, cancellationToken);
        if (license is null || license.Status == LicenseStatus.Revoked) return;
        license.Status = LicenseStatus.Expired;
        license.ValidUntilUtc = now;
    }
}
