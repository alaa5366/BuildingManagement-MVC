using System.Data;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagementMvc.Services;

/// <summary>Outcome of a platform-authorized subscription term extension.</summary>
public sealed record SubscriptionTermExtensionResult(bool Success, int ExtendedCount, string? Error);

/// <summary>
/// Extends active, past-due or expired tenant subscription terms without changing payments or deleting history.
/// All selected tenants are updated atomically and receive an append-only audit event.
/// </summary>
public sealed class TenantSubscriptionAdministrationService
{
    private readonly IDbContextFactory<AppDbContext> _dbFactory;

    public TenantSubscriptionAdministrationService(IDbContextFactory<AppDbContext> dbFactory)
        => _dbFactory = dbFactory;

    /// <summary>Extends eligible subscriptions for a bounded set of tenants and records each change.</summary>
    public async Task<SubscriptionTermExtensionResult> ExtendAsync(
        Guid actorAccountId, IReadOnlyCollection<Guid> tenantIds, int days, string? reason,
        string? correlationId = null, CancellationToken cancellationToken = default)
    {
        var ids = tenantIds is null ? Array.Empty<Guid>() : tenantIds.Where(id => id != Guid.Empty).Distinct().ToArray();
        var normalizedReason = (reason ?? string.Empty).Trim();
        if (actorAccountId == Guid.Empty || ids.Length == 0 || ids.Length > 100 ||
            days is < 1 or > 3650 || normalizedReason.Length is < 10 or > 500 || (correlationId?.Length ?? 0) > 128)
            return new(false, 0, "InvalidRequest");

        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var now = DateTime.UtcNow;

        var actorIsPlatformSuperAdmin = await (
            from assignment in db.UserRoleAssignments.AsNoTracking()
            join role in db.RoleDefinitions.AsNoTracking() on assignment.RoleKey equals role.RoleKey
            where assignment.AccountId == actorAccountId && assignment.RoleKey == "superadmin"
                && assignment.ScopeType == 0 && assignment.ScopeBuildingId == null
                && assignment.ScopeApartmentId == null && assignment.RevokedAtUtc == null
                && assignment.ValidFromUtc <= now && (assignment.ValidToUtc == null || assignment.ValidToUtc > now)
                && role.IsActive
            select assignment.RoleAssignmentId).AnyAsync(cancellationToken);
        if (!actorIsPlatformSuperAdmin) return new(false, 0, "PlatformSuperAdminRequired");

        var tenants = await db.Tenants.Where(item => ids.Contains(item.TenantId) && item.Status == TenantStatus.Active)
            .OrderBy(item => item.TenantId).ToListAsync(cancellationToken);
        if (tenants.Count != ids.Length) return new(false, 0, "TenantUnavailable");

        var subscriptions = await db.Subscriptions.Where(item => ids.Contains(item.TenantId))
            .OrderBy(item => item.TenantId).ThenByDescending(item => item.CreatedAtUtc)
            .ThenByDescending(item => item.SubscriptionId).ToListAsync(cancellationToken);
        var latestByTenant = subscriptions.GroupBy(item => item.TenantId)
            .ToDictionary(group => group.Key, group => group.First());
        if (latestByTenant.Count != ids.Length ||
            latestByTenant.Values.Any(item => item.Status is not (SubscriptionStatus.Trial or SubscriptionStatus.Active or SubscriptionStatus.PastDue or SubscriptionStatus.Expired)))
            return new(false, 0, "SubscriptionUnavailable");

        var subscriptionIds = latestByTenant.Values.Select(item => item.SubscriptionId).ToArray();
        var licenses = await db.Licenses.Where(item => subscriptionIds.Contains(item.SubscriptionId))
            .ToListAsync(cancellationToken);
        if (licenses.Any(item => item.Status == LicenseStatus.Revoked))
            return new(false, 0, "LicenseRevoked");


        foreach (var tenant in tenants)
        {
            var subscription = latestByTenant[tenant.TenantId];
            var previousPeriodStart = subscription.CurrentPeriodStartUtc;
            var previousPeriodEnd = subscription.CurrentPeriodEndUtc;
            var extensionBase = previousPeriodEnd > now ? previousPeriodEnd : now;
            var periodStart = previousPeriodEnd > now ? previousPeriodStart : now;
            var periodEnd = extensionBase.AddDays(days);
            subscription.CurrentPeriodStartUtc = periodStart;
            subscription.CurrentPeriodEndUtc = periodEnd;
            if (subscription.Status == SubscriptionStatus.Trial)
                subscription.TrialEndsAtUtc = periodEnd;
            else
                subscription.Status = SubscriptionStatus.Active;
            subscription.GraceEndsAtUtc = null;

            var license = licenses.Where(item => item.SubscriptionId == subscription.SubscriptionId)
                .OrderByDescending(item => item.IssuedAtUtc).FirstOrDefault();
            if (license is null)
            {
                license = new LicenseEntity
                {
                    LicenseId = Guid.NewGuid(),
                    TenantId = tenant.TenantId,
                    SubscriptionId = subscription.SubscriptionId,
                    LicenseCode = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(24)),
                    IssuedAtUtc = now,
                    ValidFromUtc = periodStart,
                    ValidUntilUtc = periodEnd
                };
                db.Licenses.Add(license);
            }
            license.Status = LicenseStatus.Active;
            if (license.ValidFromUtc > now) license.ValidFromUtc = periodStart;
            license.ValidUntilUtc = periodEnd;
            license.RevokedAtUtc = null;
            license.RevocationReason = null;

            db.TenantAuditEvents.Add(new TenantAuditEventEntity
            {
                TenantAuditEventId = Guid.NewGuid(),
                TenantId = tenant.TenantId,
                ActorAccountId = actorAccountId,
                OccurredAtUtc = now,
                EventType = "Subscription.TermExtended",
                ResourceType = "Subscription",
                ResourceReference = subscription.SubscriptionId.ToString("D"),
                CorrelationId = correlationId,
                SafeDetailsJson = System.Text.Json.JsonSerializer.Serialize(new
                {
                    Days = days,
                    PreviousPeriodEndUtc = previousPeriodEnd,
                    NewPeriodEndUtc = periodEnd,
                    Reason = normalizedReason
                })
            });
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return new(true, tenants.Count, null);
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync(cancellationToken);
            return new(false, 0, "ConcurrencyConflict");
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync(cancellationToken);
            return new(false, 0, "UpdateConflict");
        }
    }
}
