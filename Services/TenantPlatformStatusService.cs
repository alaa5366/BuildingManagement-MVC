using System.Data;
using System.Text.Json;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagementMvc.Services;

/// <summary>Result of a platform-level tenant lifecycle transition.</summary>
public sealed record TenantStatusChangeResult(bool Success, string? Error, TenantStatus? Status);

/// <summary>
/// Controls tenant suspension and reactivation. Tenant ownership, memberships and business data are preserved.
/// Every transition and its append-only audit event are committed atomically.
/// </summary>
public sealed class TenantPlatformStatusService
{
    private readonly IDbContextFactory<AppDbContext> _dbFactory;
    private readonly ILogger<TenantPlatformStatusService> _logger;

    public TenantPlatformStatusService(
        IDbContextFactory<AppDbContext> dbFactory,
        ILogger<TenantPlatformStatusService> logger)
    {
        _dbFactory = dbFactory;
        _logger = logger;
    }

    /// <summary>Applies an audited Active/Suspended transition after validating the platform actor and reason.</summary>
    public async Task<TenantStatusChangeResult> SetStatusAsync(
        Guid actorAccountId,
        Guid tenantId,
        TenantStatus requestedStatus,
        string? reason,
        string? correlationId,
        CancellationToken cancellationToken = default)
    {
        if (requestedStatus is not (TenantStatus.Active or TenantStatus.Suspended))
            return new(false, "InvalidTenantStatus", null);

        var normalizedReason = (reason ?? string.Empty).Trim();
        if (normalizedReason.Length is < 10 or > 500)
            return new(false, "ReasonRequired", null);

        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);

        try
        {
            if (!await IsPlatformSuperAdminAsync(db, actorAccountId, cancellationToken))
                return new(false, "PlatformSuperAdminRequired", null);

            var tenant = await db.Tenants.SingleOrDefaultAsync(
                item => item.TenantId == tenantId, cancellationToken);
            if (tenant is null)
                return new(false, "TenantNotFound", null);

            if (tenant.Status == TenantStatus.Archived)
                return new(false, "TenantArchived", tenant.Status);

            if (tenant.Status == TenantStatus.Provisioning)
                return new(false, "TenantNotReady", tenant.Status);

            if (tenant.Status == requestedStatus)
                return new(false, "AlreadyInRequestedState", tenant.Status);

            var previousStatus = tenant.Status;
            var now = DateTime.UtcNow;
            tenant.Status = requestedStatus;
            tenant.UpdatedAtUtc = now;

            db.TenantAuditEvents.Add(new TenantAuditEventEntity
            {
                TenantAuditEventId = Guid.NewGuid(),
                TenantId = tenantId,
                ActorAccountId = actorAccountId,
                OccurredAtUtc = now,
                EventType = requestedStatus == TenantStatus.Suspended
                    ? "Tenant.Suspended"
                    : "Tenant.Reactivated",
                ResourceType = "Tenant",
                ResourceReference = tenantId.ToString("D"),
                CorrelationId = string.IsNullOrWhiteSpace(correlationId)
                    ? Guid.NewGuid().ToString("N")
                    : correlationId[..Math.Min(correlationId.Length, 128)],
                SafeDetailsJson = JsonSerializer.Serialize(new
                {
                    previousStatus = previousStatus.ToString(),
                    newStatus = requestedStatus.ToString(),
                    reason = normalizedReason
                })
            });

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return new(true, null, requestedStatus);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            await transaction.RollbackAsync(cancellationToken);
            _logger.LogWarning(ex, "Concurrent tenant status change detected for {TenantId}", tenantId);
            return new(false, "TenantConcurrencyConflict", null);
        }
        catch (DbUpdateException ex)
        {
            await transaction.RollbackAsync(cancellationToken);
            _logger.LogWarning(ex, "Tenant status change failed for {TenantId}", tenantId);
            return new(false, "TenantStatusChangeConflict", null);
        }
    }

    private static async Task<bool> IsPlatformSuperAdminAsync(
        AppDbContext db, Guid actorAccountId, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        return await (
            from assignment in db.UserRoleAssignments.AsNoTracking()
            join role in db.RoleDefinitions.AsNoTracking() on assignment.RoleKey equals role.RoleKey
            join account in db.UserAccounts.AsNoTracking() on assignment.AccountId equals account.AccountId
            join person in db.Persons.AsNoTracking() on account.PersonId equals person.PersonId
            where assignment.AccountId == actorAccountId
                && assignment.RoleKey == "superadmin"
                && assignment.ScopeType == 0
                && assignment.ScopeBuildingId == null
                && assignment.ScopeApartmentId == null
                && assignment.RevokedAtUtc == null
                && assignment.ValidFromUtc <= now
                && (assignment.ValidToUtc == null || assignment.ValidToUtc > now)
                && role.IsActive
                && account.AccountStatus == 1
                && !person.IsArchived
            select assignment.RoleAssignmentId).AnyAsync(cancellationToken);
    }
}
