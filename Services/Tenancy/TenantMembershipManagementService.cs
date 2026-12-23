using System.Data;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagementMvc.Services;

/// <summary>Result of a platform tenant-membership management operation.</summary>
public sealed record TenantMembershipOperationResult(bool Success, Guid? MembershipId, string? Error);

/// <summary>
/// Manages explicit tenant memberships without altering resident, BuildingAdmin or apartment-scoped role assignments.
/// </summary>
public sealed class TenantMembershipManagementService
{
    private readonly IDbContextFactory<AppDbContext> _dbFactory;
    private readonly ILogger<TenantMembershipManagementService> _logger;

    /// <summary>Initializes the tenant membership management service.</summary>
    public TenantMembershipManagementService(
        IDbContextFactory<AppDbContext> dbFactory,
        ILogger<TenantMembershipManagementService> logger)
    {
        _dbFactory = dbFactory;
        _logger = logger;
    }

    /// <summary>Adds or reactivates an existing canonical account as a member of one active tenant.</summary>
    public async Task<TenantMembershipOperationResult> AddOrReactivateAsync(
        Guid actorAccountId, Guid tenantId, Guid accountId, TenantMembershipRole role,
        CancellationToken cancellationToken = default)
    {
        if (!Enum.IsDefined(role)) return new(false, null, "InvalidMembershipRole");
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        try
        {
            await AcquireTenantMembershipLockAsync(db, tenantId, cancellationToken);

            if (!await IsPlatformSuperAdminAsync(db, actorAccountId, cancellationToken))
                return new(false, null, "PlatformSuperAdminRequired");

            var tenantActive = await db.Tenants.AnyAsync(item =>
                item.TenantId == tenantId && item.Status == TenantStatus.Active, cancellationToken);
            if (!tenantActive) return new(false, null, "TenantUnavailable");

            var accountEligible = await (
                from account in db.UserAccounts.AsNoTracking()
                join person in db.Persons.AsNoTracking() on account.PersonId equals person.PersonId
                where account.AccountId == accountId && account.AccountStatus == 1
                    && !person.IsArchived && !string.IsNullOrWhiteSpace(person.PrimaryPhone)
                    && db.UserCredentials.Any(credential => credential.AccountId == account.AccountId
                        && credential.CredentialType == 0
                        && (credential.HashAlgorithm == "BCrypt.Net-Next" || credential.HashAlgorithm == "bcrypt-v1")
                        && credential.RevokedAtUtc == null
                        && (credential.ExpiresAtUtc == null || credential.ExpiresAtUtc > DateTime.UtcNow))
                select account.AccountId).AnyAsync(cancellationToken);
            if (!accountEligible) return new(false, null, "AccountUnavailable");

            var now = DateTime.UtcNow;
            var membership = await db.TenantMemberships.SingleOrDefaultAsync(item =>
                item.TenantId == tenantId && item.AccountId == accountId, cancellationToken);
            // Count active canonical tenant memberships, not building/apartment role assignments.
            // Serializable isolation protects this count-and-insert boundary from concurrent additions.
            if (membership is null || membership.Status != TenantMembershipStatus.Active)
            {
                var latestSubscription = await db.Subscriptions.AsNoTracking()
                    .Where(item => item.TenantId == tenantId)
                    .OrderByDescending(item => item.CreatedAtUtc).ThenByDescending(item => item.SubscriptionId)
                    .FirstOrDefaultAsync(cancellationToken);
                if (latestSubscription is not null)
                {
                    var plan = await db.SubscriptionPlans.AsNoTracking()
                        .SingleOrDefaultAsync(item => item.PlanId == latestSubscription.PlanId, cancellationToken);
                    if (plan is null)
                        return new(false, null, "SubscriptionPlanUnavailable");
                    if (plan.MaxUsers.HasValue)
                    {
                        var activeMembers = await db.TenantMemberships.CountAsync(item =>
                            item.TenantId == tenantId && item.Status == TenantMembershipStatus.Active,
                            cancellationToken);
                        if (activeMembers >= plan.MaxUsers.Value)
                            return new(false, membership?.MembershipId, "PlanUserLimitExceeded");
                    }
                }
            }
            var eventType = "Tenant.MembershipAdded";
            if (membership is null)
            {
                membership = new TenantMembershipEntity
                {
                    MembershipId = Guid.NewGuid(),
                    TenantId = tenantId,
                    AccountId = accountId,
                    Role = role,
                    Status = TenantMembershipStatus.Active,
                    CreatedAtUtc = now,
                    JoinedAtUtc = now
                };
                db.TenantMemberships.Add(membership);
            }
            else
            {
                if (membership.Status == TenantMembershipStatus.Active)
                    return new(false, membership.MembershipId, "MembershipAlreadyActive");
                membership.Role = role;
                membership.Status = TenantMembershipStatus.Active;
                membership.JoinedAtUtc = now;
                membership.RevokedAtUtc = null;
                eventType = "Tenant.MembershipReactivated";
            }

            db.TenantAuditEvents.Add(CreateAudit(tenantId, actorAccountId, now, eventType,
                "Account", accountId.ToString("D"), Guid.NewGuid().ToString("N")));
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return new(true, membership.MembershipId, null);
        }
        catch (DbUpdateException ex)
        {
            await transaction.RollbackAsync(cancellationToken);
            _logger.LogWarning(ex, "Tenant membership add/reactivate conflict for tenant {TenantId} and account {AccountId}", tenantId, accountId);
            return new(false, null, "MembershipConflict");
        }
    }

    /// <summary>Changes the tenant role while protecting the last active Owner.</summary>
    public async Task<TenantMembershipOperationResult> UpdateRoleAsync(
        Guid actorAccountId, Guid membershipId, TenantMembershipRole newRole,
        CancellationToken cancellationToken = default)
    {
        if (!Enum.IsDefined(newRole)) return new(false, null, "InvalidMembershipRole");
        Guid? targetTenantId;
        await using (var lookupDb = await _dbFactory.CreateDbContextAsync(cancellationToken))
        {
            targetTenantId = await lookupDb.TenantMemberships.AsNoTracking()
                .Where(item => item.MembershipId == membershipId)
                .Select(item => (Guid?)item.TenantId)
                .SingleOrDefaultAsync(cancellationToken);
        }
        if (!targetTenantId.HasValue) return new(false, null, "MembershipNotFound");

        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        try
        {
            await AcquireTenantMembershipLockAsync(db, targetTenantId.Value, cancellationToken);
            if (!await IsPlatformSuperAdminAsync(db, actorAccountId, cancellationToken))
                return new(false, null, "PlatformSuperAdminRequired");

            var membership = await db.TenantMemberships.SingleOrDefaultAsync(item =>
                item.MembershipId == membershipId, cancellationToken);
            if (membership is null) return new(false, null, "MembershipNotFound");
            if (membership.Status == TenantMembershipStatus.Active &&
                membership.Role == TenantMembershipRole.Owner && newRole != TenantMembershipRole.Owner)
            {
                var otherOwners = await db.TenantMemberships.CountAsync(item =>
                    item.TenantId == membership.TenantId &&
                    item.Status == TenantMembershipStatus.Active &&
                    item.Role == TenantMembershipRole.Owner &&
                    item.MembershipId != membershipId, cancellationToken);
                if (otherOwners == 0) return new(false, membershipId, "LastActiveOwnerRequired");
            }

            var oldRole = membership.Role;
            membership.Role = newRole;
            var now = DateTime.UtcNow;
            db.TenantAuditEvents.Add(CreateAudit(membership.TenantId, actorAccountId, now,
                "Tenant.MembershipRoleChanged", "Account", membership.AccountId.ToString("D"),
                $"{oldRole}->{newRole}"));
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return new(true, membershipId, null);
        }
        catch (DbUpdateException ex)
        {
            await transaction.RollbackAsync(cancellationToken);
            _logger.LogWarning(ex, "Tenant membership role update conflict for membership {MembershipId}", membershipId);
            return new(false, null, "MembershipConflict");
        }
    }

    /// <summary>Suspends or revokes a tenant membership while protecting the last active Owner.</summary>
    public async Task<TenantMembershipOperationResult> SetStatusAsync(
        Guid actorAccountId, Guid membershipId, TenantMembershipStatus status,
        CancellationToken cancellationToken = default)
    {
        if (status is not (TenantMembershipStatus.Suspended or TenantMembershipStatus.Revoked))
            return new(false, null, "InvalidMembershipStatus");

        Guid? targetTenantId;
        await using (var lookupDb = await _dbFactory.CreateDbContextAsync(cancellationToken))
        {
            targetTenantId = await lookupDb.TenantMemberships.AsNoTracking()
                .Where(item => item.MembershipId == membershipId)
                .Select(item => (Guid?)item.TenantId)
                .SingleOrDefaultAsync(cancellationToken);
        }
        if (!targetTenantId.HasValue) return new(false, null, "MembershipNotFound");

        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        try
        {
            await AcquireTenantMembershipLockAsync(db, targetTenantId.Value, cancellationToken);
            if (!await IsPlatformSuperAdminAsync(db, actorAccountId, cancellationToken))
                return new(false, null, "PlatformSuperAdminRequired");

            var membership = await db.TenantMemberships.SingleOrDefaultAsync(item =>
                item.MembershipId == membershipId, cancellationToken);
            if (membership is null) return new(false, null, "MembershipNotFound");

            if (membership.Status == TenantMembershipStatus.Active && membership.Role == TenantMembershipRole.Owner)
            {
                var otherOwners = await db.TenantMemberships.CountAsync(item =>
                    item.TenantId == membership.TenantId &&
                    item.Status == TenantMembershipStatus.Active &&
                    item.Role == TenantMembershipRole.Owner &&
                    item.MembershipId != membershipId, cancellationToken);
                if (otherOwners == 0) return new(false, membershipId, "LastActiveOwnerRequired");
            }

            membership.Status = status;
            membership.RevokedAtUtc = status == TenantMembershipStatus.Revoked ? DateTime.UtcNow : null;
            var now = DateTime.UtcNow;
            db.TenantAuditEvents.Add(CreateAudit(membership.TenantId, actorAccountId, now,
                status == TenantMembershipStatus.Suspended ? "Tenant.MembershipSuspended" : "Tenant.MembershipRevoked",
                "Account", membership.AccountId.ToString("D"), Guid.NewGuid().ToString("N")));
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return new(true, membershipId, null);
        }
        catch (DbUpdateException ex)
        {
            await transaction.RollbackAsync(cancellationToken);
            _logger.LogWarning(ex, "Tenant membership status update conflict for membership {MembershipId}", membershipId);
            return new(false, null, "MembershipConflict");
        }
    }

    private static async Task AcquireTenantMembershipLockAsync(
        AppDbContext db, Guid tenantId, CancellationToken cancellationToken)
    {
                if (!db.Database.IsSqlServer()) return;

var resource = $"BuildingManagement:TenantMembership:{tenantId:N}";
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"DECLARE @lockResult int; EXEC @lockResult = sys.sp_getapplock @Resource = {resource}, @LockMode = N'Exclusive', @LockOwner = N'Transaction', @LockTimeout = 15000; IF @lockResult < 0 THROW 51000, N'Unable to acquire tenant membership lock.', 1;",
            cancellationToken);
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
            where assignment.AccountId == actorAccountId && assignment.RoleKey == "superadmin"
                && assignment.ScopeType == 0 && assignment.ScopeBuildingId == null
                && assignment.ScopeApartmentId == null && assignment.RevokedAtUtc == null
                && assignment.ValidFromUtc <= now && (assignment.ValidToUtc == null || assignment.ValidToUtc > now)
                && role.IsActive && account.AccountStatus == 1 && !person.IsArchived
            select assignment.RoleAssignmentId).AnyAsync(cancellationToken);
    }

    private static TenantAuditEventEntity CreateAudit(
        Guid tenantId, Guid actorAccountId, DateTime occurredAtUtc,
        string eventType, string resourceType, string resourceReference, string correlationId) => new()
    {
        TenantAuditEventId = Guid.NewGuid(),
        TenantId = tenantId,
        ActorAccountId = actorAccountId,
        OccurredAtUtc = occurredAtUtc,
        EventType = eventType,
        ResourceType = resourceType,
        ResourceReference = resourceReference,
        CorrelationId = correlationId
    };
}
