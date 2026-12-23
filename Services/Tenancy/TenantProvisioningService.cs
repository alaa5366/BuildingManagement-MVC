using System.Data;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagementMvc.Services;

/// <summary>Input for a platform-supervised tenant provisioning operation.</summary>
public sealed class TenantProvisioningRequest
{
    /// <summary>Gets or sets the globally unique tenant key.</summary>
    public string TenantKey { get; set; } = "";
    /// <summary>Gets or sets the tenant display name.</summary>
    public string Name { get; set; } = "";
    /// <summary>Gets or sets the existing canonical owner account.</summary>
    public Guid OwnerAccountId { get; set; }
    /// <summary>Gets or sets the active subscription plan selected for the trial.</summary>
    public Guid PlanId { get; set; }
    /// <summary>Gets or sets whether the tenant receives a free trial.</summary>
    public bool StartTrial { get; set; } = false;
    /// <summary>Gets or sets the requested trial duration in days.</summary>
    public int TrialDays { get; set; } = 14;
    /// <summary>Gets or sets an optional UTC calendar expiry date for the trial.</summary>
    public DateTime? TrialEndDateUtc { get; set; }
    /// <summary>Gets or sets the explicitly reviewed existing buildings to assign to this tenant.</summary>
    public List<string> BuildingIds { get; set; } = new();
    /// <summary>Gets or sets the request correlation identifier.</summary>
    public string? CorrelationId { get; set; }
}

/// <summary>Outcome of tenant provisioning.</summary>
public sealed record TenantProvisioningResult(bool Success, Guid? TenantId, Guid? SubscriptionId, Guid? LicenseId, string? Error);

/// <summary>
/// Atomically provisions a tenant, owner membership, optional trial subscription, license and optional explicitly selected buildings.
/// Only a current platform SuperAdmin may perform this operation.
/// </summary>
public sealed class TenantProvisioningService
{
    private static readonly Regex TenantKeyPattern = new("^[A-Z0-9][A-Z0-9-]{1,63}$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private readonly IDbContextFactory<AppDbContext> _dbFactory;
    private readonly ILogger<TenantProvisioningService> _logger;
    private readonly int _trialDays;

    /// <summary>Initializes the tenant provisioning service.</summary>
    public TenantProvisioningService(
        IDbContextFactory<AppDbContext> dbFactory,
        ILogger<TenantProvisioningService> logger,
        IConfiguration? configuration = null)
    {
        _dbFactory = dbFactory;
        _logger = logger;
        _trialDays = Math.Clamp(configuration?.GetValue("Saas:TrialDays", 14) ?? 14, 1, 3650);
    }

    /// <summary>
    /// Creates the tenant and all initial SaaS records in one serializable database transaction.
    /// Existing buildings are assigned only when explicitly listed in the reviewed request.
    /// </summary>
    public async Task<TenantProvisioningResult> ProvisionAsync(
        Guid actorAccountId,
        TenantProvisioningRequest request,
        CancellationToken cancellationToken = default)
    {
        var tenantKey = (request.TenantKey ?? "").Trim().ToUpperInvariant();
        var name = (request.Name ?? "").Trim();
        var buildingIds = request.BuildingIds
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        var correlationId = string.IsNullOrWhiteSpace(request.CorrelationId)
            ? Guid.NewGuid().ToString("N")
            : request.CorrelationId.Trim();

        if (!TenantKeyPattern.IsMatch(tenantKey) || name.Length is < 2 or > 160 ||
            request.OwnerAccountId == Guid.Empty || request.PlanId == Guid.Empty ||
            buildingIds.Length != request.BuildingIds.Count ||
            (request.StartTrial && !request.TrialEndDateUtc.HasValue && (request.TrialDays < 1 || request.TrialDays > 3650)) ||
            buildingIds.Any(value => value.Length > 64) ||
            correlationId.Length > 128)
            return new TenantProvisioningResult(false, null, null, null, "InvalidRequest");

        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

        try
        {
            var now = DateTime.UtcNow;
            var actorIsPlatformSuperAdmin = await (
                from assignment in db.UserRoleAssignments.AsNoTracking()
                join role in db.RoleDefinitions.AsNoTracking() on assignment.RoleKey equals role.RoleKey
                where assignment.AccountId == actorAccountId
                    && assignment.RoleKey == "superadmin"
                    && assignment.ScopeType == 0
                    && assignment.ScopeBuildingId == null
                    && assignment.ScopeApartmentId == null
                    && assignment.RevokedAtUtc == null
                    && assignment.ValidFromUtc <= now
                    && (assignment.ValidToUtc == null || assignment.ValidToUtc > now)
                    && role.IsActive
                select assignment.RoleAssignmentId).AnyAsync(cancellationToken);
            if (!actorIsPlatformSuperAdmin)
                return new TenantProvisioningResult(false, null, null, null, "PlatformSuperAdminRequired");

            var ownerIsActive = await (
                from account in db.UserAccounts.AsNoTracking()
                join person in db.Persons.AsNoTracking() on account.PersonId equals person.PersonId
                where account.AccountId == request.OwnerAccountId
                    && account.AccountStatus == 1
                    && !person.IsArchived
                    && !string.IsNullOrWhiteSpace(person.PrimaryPhone)
                    && db.UserCredentials.Any(credential => credential.AccountId == account.AccountId
                        && credential.CredentialType == 0 && (credential.HashAlgorithm == "BCrypt.Net-Next" || credential.HashAlgorithm == "bcrypt-v1")
                        && credential.RevokedAtUtc == null
                        && (credential.ExpiresAtUtc == null || credential.ExpiresAtUtc > now))
                select account.AccountId).AnyAsync(cancellationToken);
            if (!ownerIsActive)
                return new TenantProvisioningResult(false, null, null, null, "OwnerAccountUnavailable");

            var plan = await db.SubscriptionPlans.AsNoTracking()
                .SingleOrDefaultAsync(item => item.PlanId == request.PlanId && item.IsActive, cancellationToken);
            if (plan is null)
                return new TenantProvisioningResult(false, null, null, null, "SubscriptionPlanUnavailable");
            if (plan.MaxBuildings.HasValue && buildingIds.Length > plan.MaxBuildings.Value)
                return new TenantProvisioningResult(false, null, null, null, "PlanBuildingLimitExceeded");

            if (await db.Tenants.AsNoTracking().AnyAsync(item => item.TenantKey == tenantKey, cancellationToken))
                return new TenantProvisioningResult(false, null, null, null, "TenantKeyAlreadyExists");

            var buildings = buildingIds.Length == 0
                ? new List<BuildingEntity>()
                : await db.Buildings.Where(item => buildingIds.Contains(item.Id)).ToListAsync(cancellationToken);
            if (buildings.Count != buildingIds.Length)
                return new TenantProvisioningResult(false, null, null, null, "BuildingNotFound");
            if (buildings.Any(item => item.TenantId.HasValue))
                return new TenantProvisioningResult(false, null, null, null, "BuildingAlreadyAssigned");

            // Explicitly selected legacy buildings bring their existing active canonical users into the tenant boundary.
            // Their building/apartment role assignments remain untouched; this only adds the separate tenant membership.
            var buildingAdministratorAccountIds = buildingIds.Length == 0
                ? new List<Guid>()
                : await (
                    from assignment in db.UserRoleAssignments.AsNoTracking()
                    join role in db.RoleDefinitions.AsNoTracking() on assignment.RoleKey equals role.RoleKey
                    join account in db.UserAccounts.AsNoTracking() on assignment.AccountId equals account.AccountId
                    join person in db.Persons.AsNoTracking() on account.PersonId equals person.PersonId
                    where (assignment.RoleKey == "admin" || assignment.RoleKey == "building-admin")
                        && role.IsActive && account.AccountStatus == 1 && !person.IsArchived
                        && assignment.ScopeType == 1 && assignment.ScopeBuildingId != null
                        && buildingIds.Contains(assignment.ScopeBuildingId)
                        && assignment.ScopeApartmentId == null
                        && assignment.RevokedAtUtc == null && assignment.ValidFromUtc <= now
                        && (assignment.ValidToUtc == null || assignment.ValidToUtc > now)
                    select account.AccountId).Distinct().ToListAsync(cancellationToken);

            var residentAccountIds = buildingIds.Length == 0
                ? new List<Guid>()
                : await (
                    from assignment in db.UserRoleAssignments.AsNoTracking()
                    join role in db.RoleDefinitions.AsNoTracking() on assignment.RoleKey equals role.RoleKey
                    join account in db.UserAccounts.AsNoTracking() on assignment.AccountId equals account.AccountId
                    join person in db.Persons.AsNoTracking() on account.PersonId equals person.PersonId
                    where assignment.RoleKey == "resident" && role.IsActive
                        && account.AccountStatus == 1 && !person.IsArchived
                        && assignment.ScopeBuildingId != null && buildingIds.Contains(assignment.ScopeBuildingId)
                        && (assignment.ScopeType == 1 || assignment.ScopeType == 2)
                        && assignment.RevokedAtUtc == null && assignment.ValidFromUtc <= now
                        && (assignment.ValidToUtc == null || assignment.ValidToUtc > now)
                        && db.ApartmentOccupancies.Any(occupancy =>
                            occupancy.PersonId == account.PersonId
                            && occupancy.BuildingId == assignment.ScopeBuildingId
                            && (assignment.ScopeType == 1 && assignment.ScopeApartmentId == null
                                || assignment.ScopeType == 2 && assignment.ScopeApartmentId == occupancy.ApartmentId)
                            && occupancy.ValidFromUtc <= now
                            && (occupancy.ValidToUtc == null || occupancy.ValidToUtc > now))
                    select account.AccountId).Distinct().ToListAsync(cancellationToken);
            var initialMemberCount = 1 + buildingAdministratorAccountIds
                .Concat(residentAccountIds)
                .Where(id => id != request.OwnerAccountId)
                .Distinct()
                .Count();
            if (plan.MaxUsers.HasValue && initialMemberCount > plan.MaxUsers.Value)
                return new TenantProvisioningResult(false, null, null, null, "PlanUserLimitExceeded");
            var tenantId = Guid.NewGuid();
            var subscriptionId = Guid.NewGuid();
            var licenseId = Guid.NewGuid();
            DateTime? trialEndsAt = null;
            if (request.StartTrial) {
                trialEndsAt = request.TrialEndDateUtc.HasValue ? new DateTime(request.TrialEndDateUtc.Value.Year, request.TrialEndDateUtc.Value.Month, request.TrialEndDateUtc.Value.Day, 23, 59, 59, DateTimeKind.Utc) : now.AddDays(request.TrialDays > 0 ? request.TrialDays : _trialDays);
                if (trialEndsAt <= now || trialEndsAt > now.AddDays(3650)) return new TenantProvisioningResult(false, null, null, null, "InvalidTrialEndDate");
            }
            var initialPeriodEnd = trialEndsAt ?? now.AddMinutes(1);

            db.Tenants.Add(new TenantEntity
            {
                TenantId = tenantId,
                TenantKey = tenantKey,
                Name = name,
                Status = TenantStatus.Active,
                IsDemo = false,
                CreatedAtUtc = now
            });

            db.TenantMemberships.Add(new TenantMembershipEntity
            {
                MembershipId = Guid.NewGuid(),
                TenantId = tenantId,
                AccountId = request.OwnerAccountId,
                Role = TenantMembershipRole.Owner,
                Status = TenantMembershipStatus.Active,
                CreatedAtUtc = now,
                JoinedAtUtc = now
            });

            var autoMembershipAccountIds = new HashSet<Guid>();
            foreach (var accountId in buildingAdministratorAccountIds.Where(id => id != request.OwnerAccountId))
            {
                if (!autoMembershipAccountIds.Add(accountId)) continue;
                db.TenantMemberships.Add(new TenantMembershipEntity
                {
                    MembershipId = Guid.NewGuid(),
                    TenantId = tenantId,
                    AccountId = accountId,
                    Role = TenantMembershipRole.Administrator,
                    Status = TenantMembershipStatus.Active,
                    CreatedAtUtc = now,
                    JoinedAtUtc = now
                });
                db.TenantAuditEvents.Add(CreateAuditEvent(
                    tenantId, actorAccountId, now, "Tenant.BuildingAdministratorMembershipCreated",
                    "Account", accountId.ToString("D"), correlationId));
            }

            foreach (var accountId in residentAccountIds.Where(id => id != request.OwnerAccountId))
            {
                if (!autoMembershipAccountIds.Add(accountId)) continue;
                db.TenantMemberships.Add(new TenantMembershipEntity
                {
                    MembershipId = Guid.NewGuid(),
                    TenantId = tenantId,
                    AccountId = accountId,
                    Role = TenantMembershipRole.Viewer,
                    Status = TenantMembershipStatus.Active,
                    CreatedAtUtc = now,
                    JoinedAtUtc = now
                });
                db.TenantAuditEvents.Add(CreateAuditEvent(
                    tenantId, actorAccountId, now, "Tenant.ResidentViewerMembershipCreated",
                    "Account", accountId.ToString("D"), correlationId));
            }
            db.Subscriptions.Add(new SubscriptionEntity
            {
                SubscriptionId = subscriptionId,
                TenantId = tenantId,
                PlanId = plan.PlanId,
                BillingCycle = request.StartTrial ? SubscriptionBillingCycle.Trial : SubscriptionBillingCycle.Monthly,
                Status = request.StartTrial ? SubscriptionStatus.Trial : SubscriptionStatus.PastDue,
                PriceAmount = 0m,
                CurrencyCode = plan.CurrencyCode,
                StartedAtUtc = now,
                CurrentPeriodStartUtc = now,
                CurrentPeriodEndUtc = initialPeriodEnd,
                TrialStartedAtUtc = request.StartTrial ? now : null,
                TrialEndsAtUtc = trialEndsAt,
                CreatedAtUtc = now
            });

            db.Licenses.Add(new LicenseEntity
            {
                LicenseId = licenseId,
                TenantId = tenantId,
                SubscriptionId = subscriptionId,
                LicenseCode = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)),
                Status = request.StartTrial ? LicenseStatus.Active : LicenseStatus.Expired,
                IssuedAtUtc = now,
                ValidFromUtc = now,
                ValidUntilUtc = initialPeriodEnd
            });

            foreach (var building in buildings)
            {
                building.TenantId = tenantId;
                db.TenantAuditEvents.Add(CreateAuditEvent(
                    tenantId, actorAccountId, now, "Building.AssignedToTenant",
                    "Building", building.Id, correlationId));
            }

            db.TenantAuditEvents.Add(CreateAuditEvent(
                tenantId, actorAccountId, now, "Tenant.Provisioned", "Tenant", tenantId.ToString("D"), correlationId));
            db.TenantAuditEvents.Add(CreateAuditEvent(
                tenantId, actorAccountId, now, "Tenant.OwnerMembershipCreated", "Account", request.OwnerAccountId.ToString("D"), correlationId));
            db.TenantAuditEvents.Add(CreateAuditEvent(
                tenantId, actorAccountId, now, request.StartTrial ? "Subscription.TrialStarted" : "Subscription.CreatedWithoutTrial", "Subscription", subscriptionId.ToString("D"), correlationId));
            db.TenantAuditEvents.Add(CreateAuditEvent(
                tenantId, actorAccountId, now, "License.Issued", "License", licenseId.ToString("D"), correlationId));

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            _logger.LogInformation(
                "Provisioned tenant {TenantId} with {BuildingCount} explicitly selected buildings, {MembershipCount} memberships and a {TrialDays}-day trial",
                tenantId, buildings.Count, autoMembershipAccountIds.Count + 1, trialEndsAt.HasValue ? (int)Math.Ceiling((trialEndsAt.Value - now).TotalDays) : 0);
            return new TenantProvisioningResult(true, tenantId, subscriptionId, licenseId, null);
        }
        catch (DbUpdateException ex)
        {
            _logger.LogWarning(ex, "Tenant provisioning conflict for key {TenantKey}", tenantKey);
            await transaction.RollbackAsync(cancellationToken);
            return new TenantProvisioningResult(false, null, null, null, "ProvisioningConflict");
        }
    }

    private static TenantAuditEventEntity CreateAuditEvent(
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
